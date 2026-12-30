using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using static Unity.Mathematics.math;

namespace DawnOfPlay.LittleSoilders.Horde
{
    /// <summary>The flat grid the horde walks on: blocked cells, distance to the nearest wall, flow directions.</summary>
    public struct HordeGrid
    {
        public float2 origin;
        public float cell;
        public int width;
        public int height;

        public int2 CellOf(float2 p)
        {
            int2 c = (int2)floor((p - origin) / cell);
            return clamp(c, int2(0, 0), int2(width - 1, height - 1));
        }

        public int IndexOf(float2 p)
        {
            int2 c = CellOf(p);
            return c.y * width + c.x;
        }

        /// <summary>x = distance to the nearest wall in metres (negative inside one), yz = direction away from it (not normalised).</summary>
        public float3 SampleDistance(in NativeArray<float> field, float2 p)
        {
            float2 u = (p - origin) / cell - 0.5f;
            u = clamp(u, float2(0f, 0f), float2(width - 1.001f, height - 1.001f));
            int2 c = (int2)floor(u);
            float2 t = u - c;
            int i = c.y * width + c.x;
            float a = field[i], b = field[i + 1], d = field[i + width], e = field[i + width + 1];
            float dist = lerp(lerp(a, b, t.x), lerp(d, e, t.x), t.y);
            float gx = lerp(b - a, e - d, t.y);
            float gy = lerp(d - a, e - b, t.x);
            return float3(dist, gx, gy);
        }
    }

    /// <summary>Numbers the jobs need, copied from <see cref="HordeSettings"/> every frame so they can be tuned while playing.</summary>
    public struct HordeTuning
    {
        public float radius;
        public float softRadius;
        public float zombieSpeed;
        public float catchUp;
        public float leaderAccel;
        public float zombieAccel;
        public float follow;
        public float pushStiffness;
        public float spreadSpeed;
        public float pressure;
        public float turnSpeed;
        public float sightRange;
        public float settle;
        public float stragglers;
        public float chaseRange;
        public float chaseKeep;
        public float chaseTime;
        public float chaseRest;
        public float chaseLeash;
    }

    public static class HordeMath
    {
        /// <summary>Eight neighbours, counter-clockwise from +x. Odd numbers are diagonals, the opposite of k is (k + 4) &amp; 7.</summary>
        public static int2 Dir8(int k)
        {
            switch (k & 7)
            {
                case 0: return int2(1, 0);
                case 1: return int2(1, 1);
                case 2: return int2(0, 1);
                case 3: return int2(-1, 1);
                case 4: return int2(-1, 0);
                case 5: return int2(-1, -1);
                case 6: return int2(0, -1);
                default: return int2(1, -1);
            }
        }

        public static float2 Dir8f(int k)
        {
            float2 d = Dir8(k);
            return (k & 1) == 1 ? d * 0.70710678f : d;
        }

        /// <summary>
        /// Is the straight line free of walls? Steps as far as the distance field says is safe, so open ground takes two or
        /// three looks instead of one per cell.
        /// </summary>
        public static bool Sees(in HordeGrid grid, in NativeArray<float> field, float2 a, float2 b, float need)
        {
            float len = length(b - a);
            if (len < 0.01f) return true;
            float2 d = (b - a) / len;
            float least = grid.cell * 0.8f;
            float at = max(field[grid.IndexOf(a)] - need - 0.35f, least);
            while (at < len)
            {
                float f = field[grid.IndexOf(a + d * at)];
                if (f < need) return false;
                at += max(f - need - 0.35f, least);
            }
            return true;
        }

        public static float2 ClosestOnSegment(float2 p, float2 a, float2 b)
        {
            float2 ab = b - a;
            float t = saturate(dot(p - a, ab) / max(lengthsq(ab), 1e-6f));
            return a + ab * t;
        }

        /// <summary>Direction of the flow field at this place, blended between the four nearest cells. Zero where nothing is known.</summary>
        public static float2 SampleFlow(in HordeGrid grid, in NativeArray<byte> flow, float2 p)
        {
            float2 u = (p - grid.origin) / grid.cell - 0.5f;
            u = clamp(u, float2(0f, 0f), float2(grid.width - 1.001f, grid.height - 1.001f));
            int2 c = (int2)floor(u);
            float2 f = u - c;
            int i = c.y * grid.width + c.x;
            float2 sum = float2(0f, 0f);
            byte k = flow[i];
            if (k != 255) sum += Dir8f(k) * ((1f - f.x) * (1f - f.y));
            k = flow[i + 1];
            if (k != 255) sum += Dir8f(k) * (f.x * (1f - f.y));
            k = flow[i + grid.width];
            if (k != 255) sum += Dir8f(k) * ((1f - f.x) * f.y);
            k = flow[i + grid.width + 1];
            if (k != 255) sum += Dir8f(k) * (f.x * f.y);
            return normalizesafe(sum);
        }

        /// <summary>How long a zombie stays down after a heavy knock. The first 0.6 seconds of it are in the air.</summary>
        public static float StunOf(int seed)
        {
            return 1.25f + 0.5f * Hash(seed + 71);
        }

        public static float Hash(int i)
        {
            return frac(sin(i * 12.9898f + 4.137f) * 43758.5453f);
        }

        /// <summary>0..1 from two whole numbers, the same every time it is asked.</summary>
        public static float Hash2(uint a, uint b)
        {
            uint h = a * 747796405u + b * 2891336453u + 1u;
            h ^= h >> 15;
            h *= 2246822519u;
            h ^= h >> 13;
            h *= 3266489917u;
            h ^= h >> 16;
            return (h & 0xffffffu) / 16777216f;
        }
    }

    /// <summary>
    /// Flow field: the cost to walk from every free cell to the target, and for every cell the neighbour to step to.
    /// Zombies that cannot see their target read this, so the horde pours around walls instead of pressing into them.
    /// </summary>
    [BurstCompile]
    public struct FlowFieldJob : IJob
    {
        public HordeGrid grid;
        public float2 target;
        public float clearance;
        /// <summary>How far to look, as walking cost (20 per metre). Everything further away keeps the direction it had.</summary>
        public int maxCost;
        [ReadOnly] public NativeArray<byte> blocked;
        [ReadOnly] public NativeArray<float> distance;
        [ReadOnly] public NativeArray<byte> before;
        public NativeArray<int> cost;
        public NativeArray<byte> flow;

        /// <summary>One list of cells for every walking cost, in a ring. A single step costs 34 at most, so 64 lists are enough, and nothing ever has to be sorted.</summary>
        const int Ring = 64;

        public void Execute()
        {
            int w = grid.width, h = grid.height, n = w * h;
            for (int i = 0; i < n; i++)
            {
                cost[i] = int.MaxValue;
                flow[i] = blocked[i] != 0 ? (byte)255 : before[i];
            }

            int start = FindFree(grid.CellOf(target));
            if (start < 0) return;

            var head = new NativeArray<int>(Ring, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            for (int k = 0; k < Ring; k++) head[k] = -1;
            var cells = new NativeList<int2>(16384, Allocator.Temp); // x = the cell, y = the next one in the same list
            cost[start] = 0;
            flow[start] = 255;
            cells.Add(int2(start, -1));
            head[0] = 0;
            int waiting = 1;
            for (int cc = 0; waiting > 0 && cc <= maxCost; cc++)
            {
                int at = head[cc & (Ring - 1)];
                head[cc & (Ring - 1)] = -1;
                while (at >= 0)
                {
                    int ci = cells[at].x;
                    at = cells[at].y;
                    waiting--;
                    if (cost[ci] != cc) continue; // there was a shorter way
                    int cx = ci % w, cy = ci / w;
                    for (int k = 0; k < 8; k++)
                    {
                        int2 d = HordeMath.Dir8(k);
                        int nx = cx + d.x, ny = cy + d.y;
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                        int ni = ny * w + nx;
                        if (blocked[ni] != 0) continue;
                        bool diagonal = (k & 1) == 1;
                        // no cutting corners
                        if (diagonal && (blocked[cy * w + nx] != 0 || blocked[ny * w + cx] != 0)) continue;
                        int step = diagonal ? 14 : 10;
                        // cells that hug a wall cost more, so the stream keeps a little off the corners
                        if (distance[ni] < clearance) step += 20;
                        int nc = cc + step;
                        if (nc >= cost[ni]) continue;
                        cost[ni] = nc;
                        flow[ni] = (byte)((k + 4) & 7);
                        int b = nc & (Ring - 1);
                        cells.Add(int2(ni, head[b]));
                        head[b] = cells.Length - 1;
                        waiting++;
                    }
                }
            }
            cells.Dispose();
            head.Dispose();
        }

        int FindFree(int2 c)
        {
            int w = grid.width, h = grid.height;
            if (blocked[c.y * w + c.x] == 0) return c.y * w + c.x;
            for (int r = 1; r < 16; r++)
            {
                for (int y = -r; y <= r; y++)
                {
                    for (int x = -r; x <= r; x++)
                    {
                        if (abs(x) != r && abs(y) != r) continue;
                        int nx = c.x + x, ny = c.y + y;
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                        if (blocked[ny * w + nx] == 0) return ny * w + nx;
                    }
                }
            }
            return -1;
        }
    }

    /// <summary>Sorts the zombies into a coarse grid (counting sort) so each one only looks at its close neighbours.</summary>
    [BurstCompile]
    public struct BuildHashJob : IJob
    {
        public int count;
        public float2 origin;
        public float invCell;
        public int width;
        public int height;
        [ReadOnly] public NativeArray<float2> pos;
        public NativeArray<int> cellStart;
        public NativeArray<int> sorted;
        public NativeArray<int> agentCell;

        public void Execute()
        {
            int cells = width * height;
            for (int c = 0; c <= cells; c++) cellStart[c] = 0;
            for (int i = 0; i < count; i++)
            {
                int2 c = clamp((int2)floor((pos[i] - origin) * invCell), int2(0, 0), int2(width - 1, height - 1));
                int ci = c.y * width + c.x;
                agentCell[i] = ci;
                cellStart[ci + 1]++;
            }
            for (int c = 0; c < cells; c++) cellStart[c + 1] += cellStart[c];

            var cursor = new NativeArray<int>(cells, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            for (int c = 0; c < cells; c++) cursor[c] = cellStart[c];
            for (int i = 0; i < count; i++)
            {
                int ci = agentCell[i];
                sorted[cursor[ci]] = i;
                cursor[ci] = cursor[ci] + 1;
            }
            cursor.Dispose();
        }
    }

    /// <summary>
    /// One step of the horde. Zombie 0 is the leader and goes where the stick says. Everyone else heads for their target
    /// (straight if they can see it, along the flow field if not), copies the leader's speed once inside the pack,
    /// shoves away from neighbours and slides along walls. Reads last frame's positions, writes this frame's.
    /// </summary>
    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
    public struct HordeSimJob : IJobParallelFor
    {
        public float dt;
        public HordeTuning t;
        public HordeGrid grid;
        [ReadOnly] public NativeArray<float> distance;
        [ReadOnly] public NativeArray<byte> flowA;
        [ReadOnly] public NativeArray<byte> flowB;

        public float2 hashOrigin;
        public float hashInvCell;
        public int hashWidth;
        public int hashHeight;
        [ReadOnly] public NativeArray<int> cellStart;
        [ReadOnly] public NativeArray<int> sorted;

        [ReadOnly] public NativeArray<float2> posIn;
        [ReadOnly] public NativeArray<float2> velIn;
        [ReadOnly] public NativeArray<float> headingIn;
        [ReadOnly] public NativeArray<float> speedMul;
        [ReadOnly] public NativeArray<byte> group;
        [WriteOnly] public NativeArray<float2> posOut;
        [WriteOnly] public NativeArray<float2> velOut;
        [WriteOnly] public NativeArray<float> headingOut;
        /// <summary>0 = pushing for a place in the pack, 1 = settled. Each zombie only touches its own entry.</summary>
        public NativeArray<float> calm;

        public float2 targetA;
        public float2 targetB;
        public float packA;
        public float packB;
        public float2 leaderWish;
        public float2 leaderVel;
        /// <summary>The zombie the stick drives, or -1 when the stick drives the whole group.</summary>
        public int leaderIndex;
        public float time;
        [ReadOnly] public NativeArray<float2> civPos;
        [ReadOnly] public NativeArray<byte> civKind;
        public int civCount;
        public int frame;
        /// <summary>A number that stays with the zombie when it moves to another place in the arrays.</summary>
        [ReadOnly] public NativeArray<int> seed;
        public NativeArray<int> chaseTarget;
        /// <summary>Above zero: seconds of chase left. Below zero: seconds of rest before the next one.</summary>
        public NativeArray<float> chaseTimer;
        [ReadOnly] public NativeArray<float4> cars;
        public int carCount;
        public float carRadius;
        /// <summary>What stands near the horde and can be climbed: buildings, and cars that are stuck.</summary>
        [ReadOnly] public NativeArray<HouseShape> houses;
        public int houseCount;
        [ReadOnly] public NativeArray<float> heightIn;
        [WriteOnly] public NativeArray<float> heightOut;
        /// <summary>Seconds a zombie still lies on the ground.</summary>
        public NativeArray<float> stun;
        /// <summary>Speed a hit gave it this frame, used up here.</summary>
        public NativeArray<float2> shove;
        /// <summary>Speed up or down while it is in the air, m/s.</summary>
        public NativeArray<float> lift;
        /// <summary>0 = has just landed or got up and squeezes in slowly, 1 = pushes for its place like everybody else.</summary>
        public NativeArray<float> room;
        public float2 boundsMin;
        public float2 boundsMax;
        /// <summary>1 = a very big horde: everybody looks at his neighbours only every other frame, half of them in each.</summary>
        public byte thrifty;

        const float Gravity = 16f;

        public void Execute(int i)
        {
            float2 p = posIn[i];
            float2 v = velIn[i];
            bool leader = i == leaderIndex;
            float air = lift[i];
            float roomy = min(room[i] + dt * 1.5f, 1f), ease = saturate(roomy); // below zero = still under the ruins

            float2 wish;
            float accel;
            float push = 0f;
            float reach = 0f;
            float settled = leader ? 0f : calm[i];
            float height = heightIn[i];
            bool climber = false;

            int at = -1;
            float outside = 1e5f;
            for (int h = 0; h < houseCount; h++)
            {
                float o = houses[h].Outside(p);
                if (o >= outside) continue;
                outside = o;
                at = h;
            }
            HouseShape house = at >= 0 ? houses[at] : default(HouseShape);

            float down = leader ? 0f : stun[i];
            float2 kick = shove[i];
            if (lengthsq(kick) > 0.01f)
            {
                v = v * 0.2f + kick;
                shove[i] = float2(0f, 0f);
            }
            if (leader)
            {
                wish = leaderWish;
                accel = t.leaderAccel;
            }
            else
            {
                bool a = group[i] == 0;
                float2 target = a ? targetA : targetB;
                float pack = a ? packA : packB;
                float2 to = target - p;
                float real = length(to);
                float pace = length(leaderVel);
                float2 way = leaderVel / max(pace, 0.01f);
                float2 along = leaderVel * t.follow;
                bool march = leaderIndex < 0 && pace > 0.6f;
                if (march)
                {
                    // group control, on the move: whoever is in front of the steering point does not wait for it and does not turn
                    // back to it. He goes where the stick says like all the others, so the whole horde starts and turns as one
                    float front = -dot(to, way);
                    if (front > 0f)
                    {
                        to += way * (front * saturate((pace - 0.6f) / 1.5f));
                        along *= 1f - 0.5f * saturate((front - pack * 1.3f - 1f) / (pack + 2f)); // too far in front: the others have to get there first
                    }
                }
                float dist = length(to);
                float2 dir = float2(0f, 0f);
                if (dist > 0.01f && dist > pack * 0.79f)
                {
                    if (dist < t.sightRange && Sees(p, p + to, dist)) dir = to / dist;
                    else
                    {
                        dir = a ? SampleFlow(flowA, p) : SampleFlow(flowB, p);
                        if (lengthsq(dir) < 0.01f) dir = to / dist;
                    }
                }

                // outside the pack: run for the target. inside: just drift along with the leader.
                float seek = smoothstep(pack * 0.8f, pack * 1.2f + 0.5f, dist);
                if (march && seek < 0.95f && (Wall(p + way * 1.7f) || Wall(p + way * 0.8f)))
                {
                    // a wall right in front of him: round it, the way the paths lead on, instead of pushing against it
                    float2 detour = a ? SampleFlow(flowA, p) : SampleFlow(flowB, p);
                    if (lengthsq(detour) > 0.01f && dot(detour, way) > -0.3f) along = detour * (length(along) * 1.15f);
                }
                float far = saturate((dist - pack * 1.5f) / (pack + 2f));
                float speed = t.zombieSpeed * speedMul[i] * (1f + t.catchUp * far);
                push = speed * seek;
                reach = real / max(pack, 1f);
                wish = dir * (push * (1f - settled)) + along * (1f - seek);

                // stragglers: now and then a zombie dawdles for a few seconds while the horde moves on. It then finds
                // itself outside the pack and runs to catch up, by its own way round if a wall has come between.
                if (t.stragglers > 0f && reach < 3f && lengthsq(leaderVel) > 0.36f)
                {
                    float period = 2.5f + 2.5f * HordeMath.Hash(seed[i] + 911);
                    uint slot = (uint)(time / period + HordeMath.Hash(seed[i] + 37) * 16f);
                    if (HordeMath.Hash2((uint)seed[i], slot) < t.stragglers) wish *= 0.12f;
                }

                // prey: a zombie that sees someone close by locks on and stays on him for a few seconds, even when he runs. It lets
                // go when the time is up, when he is too far off, or when the horde is left too far behind, and rests before the next.
                float timer = chaseTimer[i];
                if (timer > 0f)
                {
                    int c = chaseTarget[i];
                    timer -= dt;
                    bool keep = c >= 0 && c < civCount && civKind[c] != 255 && real < pack + t.chaseLeash + 4f;
                    if (keep)
                    {
                        float2 d = civPos[c] - p;
                        float away = length(d);
                        // the last second is only for those who almost have him
                        keep = away < t.chaseKeep && (timer > 1f || (timer > 0f && away < 2.5f));
                        if (keep)
                        {
                            wish = d / max(away, 0.05f) * (t.zombieSpeed * speedMul[i] * 1.15f);
                            settled = 0f;
                        }
                    }
                    if (!keep) timer = -t.chaseRest;
                }
                else if (timer < 0f) timer = min(timer + dt, 0f);
                else if (civCount > 0 && ((i + frame) & 3) == 0 && real < pack + t.chaseLeash)
                {
                    float best = t.chaseRange * t.chaseRange;
                    int prey = -1;
                    for (int c = 0; c < civCount; c++)
                    {
                        if (civKind[c] == 255) continue;
                        float d2 = distancesq(civPos[c], p);
                        if (d2 < best)
                        {
                            best = d2;
                            prey = c;
                        }
                    }
                    if (prey >= 0 && HordeMath.Sees(grid, distance, p, civPos[prey], t.radius * 0.7f))
                    {
                        chaseTarget[i] = prey;
                        timer = t.chaseTime + 1f;
                    }
                }
                chaseTimer[i] = timer;

                // a building under attack, or a car stuck among them: they throw themselves at it. Everybody picks a place on top
                // and a new one every other second, so the mass keeps seething. When it is called off they let go one after the
                // other, not all at once.
                bool onIt = at >= 0 && house.standing != 0 && (house.attack != 0 || house.released < HordeMath.Hash(seed[i] + 5) * 0.6f);
                if (onIt && (timer <= 0f || height > 0.05f) && outside < house.reach)
                {
                    climber = HordeMath.Hash(seed[i] + 77) < house.climbers;
                    uint turn = (uint)(time / (1.3f + 1.3f * HordeMath.Hash(seed[i] + 31)) + HordeMath.Hash(seed[i] + 19) * 8f);
                    float r1 = HordeMath.Hash2((uint)seed[i] + 201u, turn);
                    float r2 = HordeMath.Hash2((uint)seed[i] + 409u, turn);
                    bool below = height < house.wall - 0.3f;
                    // a high wall is taken in heaps, wide at the foot and narrow at the top; a low one all along
                    float2 spot = below && house.wall > 4.5f
                        ? house.Column(house.Local(p), r1, saturate(height / max(house.climbTo, 1f)))
                        : (float2(r1, r2) * 2f - 1f) * house.half * 0.94f;
                    float2 go = house.World(spot) - p;
                    float left = length(go);
                    wish = go / max(left, 0.01f) * (t.zombieSpeed * speedMul[i] * (below ? house.rush : 0.6f) * saturate(left / 0.5f));
                    settled = 0f;
                }
                accel = t.zombieAccel;
            }
            if (down > 0f)
            {
                // knocked down: slides to a stop, lies there, gets up again
                down = max(0f, down - dt);
                if (height < 0.3f)
                {
                    wish = float2(0f, 0f);
                    accel = 3.5f;
                    settled = 0f;
                    climber = false;
                }
                stun[i] = down;
            }
            v = lerp(v, wish, 1f - exp(-accel * dt));

            // neighbours: hard cores push apart, the soft ring around them only nudges
            float2 hard = float2(0f, 0f);
            float2 soft = float2(0f, 0f);
            float hardReach = t.radius * 2f;
            float softReach = t.softRadius * 2f;
            float softBand = max(softReach - hardReach, 0.001f);
            int2 hc = clamp((int2)floor((p - hashOrigin) * hashInvCell), int2(0, 0), int2(hashWidth - 1, hashHeight - 1));
            bool turns = thrifty != 0 && !leader && height <= 0f && down <= 0f && ease >= 1f, rests = turns && ((seed[i] + frame) & 1) == 0;
            float twice = turns ? 2f : 1f; // what he did not do in the last frame
            for (int y = max(hc.y - 1, 0); !rests && y <= min(hc.y + 1, hashHeight - 1); y++)
            {
                for (int x = max(hc.x - 1, 0); x <= min(hc.x + 1, hashWidth - 1); x++)
                {
                    int c = y * hashWidth + x;
                    int end = cellStart[c + 1];
                    for (int s = cellStart[c]; s < end; s++)
                    {
                        int j = sorted[s];
                        if (j == i) continue;
                        float2 d = p - posIn[j];
                        float d2 = lengthsq(d);
                        if (d2 >= softReach * softReach) continue;
                        if (abs(heightIn[j] - height) > 0.55f) continue; // one above the other
                        float dl = sqrt(d2);
                        float2 n;
                        if (dl > 0.0001f) n = d / dl;
                        else
                        {
                            float ang = (i * 7 + j) * 2.399963f;
                            n = float2(cos(ang), sin(ang));
                            if (i < j) n = -n;
                        }
                        // the leader is heavy: the horde parts for him, he barely notices them
                        float share = leader ? 0.08f : (j == leaderIndex ? 1f : 0.5f);
                        if (dl < hardReach) hard += n * (hardReach - dl) * share;
                        else soft += n * (1f - (dl - hardReach) / softBand) * share;
                    }
                }
            }
            float hardLen = length(hard);
            float maxPush = t.radius * 0.6f;
            if (hardLen > maxPush) hard *= maxPush / hardLen;
            float softLen = length(soft);
            if (softLen > 1.5f) soft *= 1.5f / softLen;
            // nobody is squeezed aside faster than he can stumble. When a whole roof full of them comes down on one spot they
            // spread out within half a second instead of bursting apart in one frame
            hard *= turns ? min(t.pushStiffness * 1.6f, 0.9f) : t.pushStiffness;
            float squeezed = length(hard), fastest = lerp(1.6f, 6f, ease) * dt * twice;
            if (squeezed > fastest) hard *= fastest / squeezed;

            float2 pn = p + (v + soft * (t.spreadSpeed * twice)) * dt + hard;

            // cars shove aside whoever they do not run over
            for (int c = 0; c < carCount && height < 0.6f; c++)
            {
                float4 car = cars[c];
                float2 d = pn - HordeMath.ClosestOnSegment(pn, car.xy, car.zw);
                float dl = length(d);
                float need = carRadius + t.radius;
                if (dl < need && dl > 0.0001f) pn += d / dl * min(need - dl, 0.35f);
            }

            // up the wall, on to the roof, and down again. Whoever loses his hold falls like anything else, faster and faster
            bool atHouse = false;
            float impact = 0f;
            float2 l = at >= 0 ? house.Local(pn) : float2(0f, 0f);
            float gap = at >= 0 ? house.OutsideLocal(l) : 1e5f;
            if (at >= 0 && house.standing != 0 && gap < house.ramp + 0.6f)
            {
                atHouse = gap < 1f && (house.attack != 0 || height > 0.05f); // otherwise it is a wall like any other
                float skin = t.radius * 0.8f;
                if (gap < 0.05f && height > house.wall - 0.3f)
                {
                    float roof = house.RoofAtLocal(l);
                    if (house.sink > 0f)
                    {
                        // it falls under their feet: they come down with it, some a little later than others
                        if (height > roof)
                        {
                            air -= Gravity * (0.86f + 0.14f * HordeMath.Hash(seed[i] + 91)) * dt;
                            height = max(height + air * dt, roof);
                        }
                        else height = min(height + 5f * dt, roof); // still on the way up when it gave way
                        if (height <= roof) air = -house.sink;
                    }
                    else
                    {
                        height += clamp(roof - height, -12f * dt, 5f * dt);
                        air = 0f;
                    }
                }
                else
                {
                    float climb = (2.6f + 2.2f * HordeMath.Hash(seed[i] + 13)) * house.climbRate * dt;
                    bool touching = gap < skin + 0.14f;
                    bool slips = house.slip > HordeMath.Hash(seed[i] + 23);
                    // too small a horde: the heap gets thinner towards its top, and its top is as far as they get.
                    // big enough: a ragged front that floods upwards and closes when it reaches the edge
                    float place = HordeMath.Hash(seed[i] + 57);
                    float top = house.climbTo * (house.full != 0
                        ? lerp(0.62f + 0.38f * place, 1f, saturate((house.climbTo / max(house.wall, 0.1f) - 0.8f) * 5f))
                        : 1f - pow(1f - 0.99f * place, 0.8f));
                    top = min(top, house.wall) + 0.1f;
                    float goal = 0f;
                    if (climber && !slips)
                    {
                        if (touching) goal = top;
                        // in front of the wall they climb over each other, in layers, higher the closer they get
                        else if (gap < house.ramp) goal = min(floor(HordeMath.Hash(seed[i] + 57) * 5f) * 0.72f, min(house.heap * (1f - gap / house.ramp), top));
                    }
                    if (height < goal)
                    {
                        height = min(height + climb, goal);
                        air = 0f;
                    }
                    else if (height > goal) Fall(ref height, ref air, goal, ref impact);
                    else air = 0f;
                    if (slips && height > 0.2f) l += house.NormalLocal(l) * (2.6f * dt);
                    if (slips && impact > 2f && !leader) stun[i] = max(stun[i], 0.4f + 0.2f * HordeMath.Hash(seed[i] + 41)); // lands on his back
                    // not high enough yet: stay outside, against the wall
                    if (house.OutsideLocal(l) < skin && height < house.wall - 0.15f) l = house.PushOutLocal(l, skin);
                    pn = house.World(l);
                }
            }
            else if (height > 0f) Fall(ref height, ref air, 0f, ref impact);
            else air = 0f;
            if (impact > 4.5f && height <= 0f)
            {
                // a hard landing: they bounce, a few go over
                air = min(impact * 0.2f * (0.6f + 0.8f * HordeMath.Hash(seed[i] + 93)), 2.8f);
                height = 0.002f;
                roomy = 0f;
                if (!leader && impact > 6.5f && HordeMath.Hash2((uint)seed[i] + 77u, (uint)frame) < 0.3f) stun[i] = max(stun[i], 0.4f + 0.24f * HordeMath.Hash(seed[i] + 95)); // short, or it would look thrown: see StunOf
            }
            lift[i] = air;
            room[i] = roomy;

            // walls
            for (int it = 0; it < 2 && !atHouse; it++)
            {
                float3 s = grid.SampleDistance(distance, pn);
                float pen = t.radius - s.x;
                if (pen <= 0f) break;
                float2 n = s.yz;
                float nl = length(n);
                if (nl < 0.0001f) break;
                pn += n / nl * pen;
            }
            pn = clamp(pn, boundsMin, boundsMax);

            float2 moved = (pn - p) / dt;
            float movedLen = length(moved);
            float maxMoved = t.zombieSpeed * 1.8f;
            if (movedLen > maxMoved) moved *= maxMoved / movedLen;

            float hd = headingIn[i];
            // who is being squeezed looks where he wants to go, not where he is pushed
            float2 face = leader ? v : lerp(moved, v, lerp(0.95f, 0.5f, ease));
            if (lengthsq(face) > 0.2f)
            {
                float want = atan2(face.x, face.y);
                float diff = want - hd;
                diff -= round(diff / (2f * PI)) * 2f * PI;
                hd += diff * (1f - exp(-t.turnSpeed * dt));
            }

            if (!leader)
            {
                // once the leader stands still, a zombie near the pack that cannot get any closer stops shoving,
                // so the pack comes to rest instead of boiling. Everyone wakes up the moment the leader moves.
                if (lengthsq(leaderVel) > 0.36f) settled -= 2.5f * dt;
                else if (reach < 1.7f && push > 0.5f) settled += ((1f - saturate(movedLen / (push * 0.6f))) * 2f - 0.5f) * t.settle * dt;
                else settled -= dt;
                calm[i] = saturate(settled);
            }

            heightOut[i] = height;
            posOut[i] = pn;
            // a blocked zombie keeps only part of its push, so pressure does not pile up in a crowd
            velOut[i] = leader ? lerp(moved, v, 0.6f) : lerp(moved, v, t.pressure);
            headingOut[i] = hd;
        }

        /// <summary>One frame of falling, down to this height at most. impact = the speed it arrives with, 0 while it is still in the air.</summary>
        void Fall(ref float height, ref float speed, float floor, ref float impact)
        {
            speed -= Gravity * dt;
            height += speed * dt;
            if (height > floor) return;
            height = floor;
            impact = -speed;
            speed = 0f;
        }

        bool Sees(float2 a, float2 b, float dist)
        {
            return HordeMath.Sees(grid, distance, a, b, t.radius * 0.7f);
        }

        /// <summary>No room for a zombie at this place.</summary>
        bool Wall(float2 p)
        {
            return grid.SampleDistance(distance, p).x < t.radius * 1.2f;
        }

        float2 SampleFlow(NativeArray<byte> flow, float2 p)
        {
            return HordeMath.SampleFlow(grid, flow, p);
        }
    }

    /// <summary>
    /// Something zombies climb: a building, or a car that is stuck in the crowd. A box with a flat or a gable roof that may stand
    /// at an angle. 'Local' is measured from its middle along its own sides.
    /// </summary>
    public struct HouseShape
    {
        public byte standing;
        /// <summary>Zombies near it go for it.</summary>
        public byte attack;
        /// <summary>The horde is big enough: everybody goes all the way up. 0 = they heap up as far as climbTo and no further.</summary>
        public byte full;
        public float2 centre;
        public float2 half;
        /// <summary>Cosine and sine of its turn.</summary>
        public float2 axis;
        /// <summary>Height of the edge, and of the gable above it (0 = flat).</summary>
        public float wall;
        public float rise;
        /// <summary>Zombies up to this far from the walls join in.</summary>
        public float reach;
        /// <summary>Share of them that climbs; the rest hammers at the walls.</summary>
        public float climbers;
        /// <summary>How far up they get right now, in metres.</summary>
        public float climbTo;
        /// <summary>0..1: the share that has lost its grip and falls.</summary>
        public float slip;
        /// <summary>Height of the heap in front of the walls and how far out it starts, in metres.</summary>
        public float heap;
        public float ramp;
        /// <summary>Speed on the ground towards it, 1 = normal, and up the wall.</summary>
        public float rush;
        public float climbRate;
        /// <summary>Seconds since the attack was called off.</summary>
        public float released;
        /// <summary>How fast the roof is going down, m/s.</summary>
        public float sink;

        public float2 Local(float2 p)
        {
            float2 d = p - centre;
            return float2(dot(d, axis), dot(d, float2(-axis.y, axis.x)));
        }

        public float2 World(float2 l)
        {
            return centre + axis * l.x + float2(-axis.y, axis.x) * l.y;
        }

        /// <summary>Metres outside the walls, negative inside.</summary>
        public float OutsideLocal(float2 l)
        {
            float2 q = abs(l) - half;
            float m = max(q.x, q.y);
            return m > 0f ? length(max(q, 0f)) : m;
        }

        public float Outside(float2 p)
        {
            return OutsideLocal(Local(p));
        }

        public float RoofAtLocal(float2 l)
        {
            return wall + rise * saturate(1f - abs(l.y) / half.y);
        }

        public float2 NormalLocal(float2 l)
        {
            float2 q = abs(l) - half;
            return q.x > q.y ? float2(l.x < 0f ? -1f : 1f, 0f) : float2(0f, l.y < 0f ? -1f : 1f);
        }

        public float2 PushOutLocal(float2 l, float keep)
        {
            float2 q = abs(l) - half;
            if (q.x > q.y) l.x = (l.x < 0f ? -1f : 1f) * (half.x + keep);
            else l.y = (l.y < 0f ? -1f : 1f) * (half.y + keep);
            return l;
        }

        /// <summary>
        /// Where to push on a high wall: the nearest of a few heaps along the side the zombie stands at. up = 0 at the foot,
        /// where the heap is wide, 1 at its top, where it is narrow.
        /// </summary>
        public float2 Column(float2 l, float r, float up)
        {
            float2 q = abs(l) - half;
            bool onX = q.x > q.y;
            float s = onX ? l.y : l.x;
            float len = onX ? half.y : half.x;
            float n = max(1f, round(len * 2f / 6.5f));
            float w = len * 2f / n;
            float k = clamp(floor((s + len) / w), 0f, n - 1f);
            float middle = -len + (k + 0.5f) * w;
            float along = clamp(middle + (r * 2f - 1f) * lerp(w * 0.6f, 0.7f, up), -len + 0.3f, len - 0.3f);
            return onX ? float2((l.x < 0f ? -1f : 1f) * (half.x - 1f), along) : float2(along, (l.y < 0f ? -1f : 1f) * (half.y - 1f));
        }
    }

    /// <summary>Distance of every cell to the nearest wall, negative inside one. Run again when a building falls.</summary>
    [BurstCompile]
    public struct DistanceFieldJob : IJob
    {
        public int width;
        public int height;
        public float cell;
        [ReadOnly] public NativeArray<byte> blocked;
        [WriteOnly] public NativeArray<float> distance;

        public void Execute()
        {
            int n = width * height;
            var outside = new NativeArray<float>(n, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            var inside = new NativeArray<float>(n, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            for (int i = 0; i < n; i++)
            {
                bool solid = blocked[i] != 0;
                outside[i] = solid ? 0f : 1e6f;
                inside[i] = solid ? 1e6f : 0f;
            }
            Sweep(outside);
            Sweep(inside);
            for (int i = 0; i < n; i++) distance[i] = blocked[i] != 0 ? -(inside[i] - 0.5f) * cell : (outside[i] - 0.5f) * cell;
            outside.Dispose();
            inside.Dispose();
        }

        void Sweep(NativeArray<float> d)
        {
            const float Diag = 1.41421356f;
            int w = width, h = height;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    float v = d[i];
                    if (x > 0) v = min(v, d[i - 1] + 1f);
                    if (y > 0)
                    {
                        v = min(v, d[i - w] + 1f);
                        if (x > 0) v = min(v, d[i - w - 1] + Diag);
                        if (x < w - 1) v = min(v, d[i - w + 1] + Diag);
                    }
                    d[i] = v;
                }
            }
            for (int y = h - 1; y >= 0; y--)
            {
                for (int x = w - 1; x >= 0; x--)
                {
                    int i = y * w + x;
                    float v = d[i];
                    if (x < w - 1) v = min(v, d[i + 1] + 1f);
                    if (y < h - 1)
                    {
                        v = min(v, d[i + w] + 1f);
                        if (x < w - 1) v = min(v, d[i + w + 1] + Diag);
                        if (x > 0) v = min(v, d[i + w - 1] + Diag);
                    }
                    d[i] = v;
                }
            }
        }
    }

    /// <summary>Middle and size of the horde, for the camera and the steering, and how many are on each building or car.</summary>
    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
    public struct HordeStatsJob : IJob
    {
        public int count;
        public float2 focus;
        /// <summary>Whoever is this close to the focus counts fully for the middle of the main body, further out less and less.</summary>
        public float reach;
        [ReadOnly] public NativeArray<HouseShape> houses;
        public int houseCount;
        [ReadOnly] public NativeArray<float2> pos;
        [ReadOnly] public NativeArray<float> height;
        /// <summary>0 = middle, 1 = middle of the main body, 2 = (typical, largest) distance from the middle.</summary>
        [WriteOnly] public NativeArray<float2> result;
        public NativeArray<int> onHouse;
        /// <summary>How high the highest one on it is.</summary>
        public NativeArray<float> peak;

        public void Execute()
        {
            for (int h = 0; h < onHouse.Length; h++)
            {
                onHouse[h] = 0;
                peak[h] = 0f;
            }
            float2 sum = float2(0f, 0f), coreSum = float2(0f, 0f);
            float inCore = 0f;
            for (int i = 0; i < count; i++)
            {
                float2 p = pos[i];
                sum += p;
                // somebody who is stuck behind a wall or runs after his prey does not hold up the rest
                float with = 0.03f + 0.97f * (1f - smoothstep(reach, reach * 1.8f + 2f, distance(p, focus)));
                coreSum += p * with;
                inCore += with;
                for (int h = 0; h < houseCount; h++)
                {
                    float o = houses[h].Outside(p);
                    if (o >= 0.7f && (height[i] <= 0.3f || o >= houses[h].ramp + 0.6f)) continue;
                    onHouse[h] = onHouse[h] + 1;
                    peak[h] = max(peak[h], height[i]);
                }
            }
            float2 middle = sum / max(count, 1);
            float sq = 0f, largest = 0f;
            for (int i = 0; i < count; i++)
            {
                float d = distancesq(pos[i], middle);
                sq += d;
                largest = max(largest, d);
            }
            result[0] = middle;
            result[1] = inCore > 0f ? coreSum / inCore : middle;
            result[2] = float2(sqrt(sq / max(count, 1)), sqrt(largest));
        }
    }

    /// <summary>
    /// Something that hits the horde this frame: a capsule from a to b (the same point = a circle). Inside the radius a share of
    /// the zombies dies, everybody else up to the knock radius is thrown and lies on the ground for a moment (a car only pushes
    /// them aside).
    /// </summary>
    public struct HitShape
    {
        public float2 a;
        public float2 b;
        public float radius;
        public float killShare;
        public float knockRadius;
        public float knockShare;
        /// <summary>Speed it gives them, m/s.</summary>
        public float power;
        /// <summary>The way it moves. They are carried along a little.</summary>
        public float2 push;
        /// <summary>1 = a car: pushes to both sides like a snow plough. Whoever it does not kill stays on his feet.</summary>
        public byte plough;
        /// <summary>Nobody higher up than this is hit. 0 = 1.2 m, about the height of a zombie.</summary>
        public float top;
        /// <summary>The same number = the same luck: a car that takes several frames to pass over somebody decides once.</summary>
        public uint salt;
    }

    /// <summary>Works out whom the hit shapes kill and whom they knock down. hit: 0 = lives, otherwise the shape's number + 1.</summary>
    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
    public struct HitJob : IJobParallelFor
    {
        public int shapeCount;
        public int immune;
        [ReadOnly] public NativeArray<HitShape> shapes;
        [ReadOnly] public NativeArray<float2> pos;
        [ReadOnly] public NativeArray<float> height;
        [ReadOnly] public NativeArray<int> seed;
        [WriteOnly] public NativeArray<byte> hit;
        public NativeArray<float> stun;
        [WriteOnly] public NativeArray<float2> shove;
        /// <summary>Everybody around a heavy hit wakes up, so the crowd closes again behind a car.</summary>
        public NativeArray<float> calm;

        public void Execute(int i)
        {
            byte h = 0;
            if (i != immune)
            {
                float2 p = pos[i];
                for (int s = 0; s < shapeCount; s++)
                {
                    HitShape k = shapes[s];
                    if (height[i] > (k.top > 0f ? k.top : 1.2f)) continue;
                    float reach = max(k.radius, k.knockRadius);
                    float2 d = p - HordeMath.ClosestOnSegment(p, k.a, k.b);
                    float d2 = lengthsq(d);
                    if (k.knockRadius > 0f && d2 < (reach + 7f) * (reach + 7f)) calm[i] = 0f;
                    if (d2 >= reach * reach) continue;
                    float dl = sqrt(d2);
                    if (dl < k.radius && HordeMath.Hash2((uint)seed[i], k.salt) < k.killShare)
                    {
                        h = (byte)(s + 1);
                        break;
                    }
                    if (k.plough != 0)
                    {
                        // next to the car: out of its way, the closer the harder
                        if (stun[i] > 0f) continue;
                        float2 side = float2(k.push.y, -k.push.x);
                        float across = dot(p - k.a, side);
                        if (abs(across) < 0.25f) across = HordeMath.Hash(seed[i] + 87) - 0.5f;
                        float close = 1f - saturate((dl - k.radius) / max(reach - k.radius, 0.01f));
                        shove[i] = normalizesafe(side * sign(across) + k.push * 0.4f) * (k.power * 0.5f * (0.3f + 0.7f * close) * (0.8f + 0.4f * HordeMath.Hash(seed[i] + 88)));
                        continue;
                    }
                    // not again while it is still flying or lying from the last one
                    if (stun[i] > 0.5f || HordeMath.Hash2((uint)seed[i] + 9001u, k.salt) >= k.knockShare) continue;
                    float2 dir = normalizesafe(d) + k.push * 0.6f;
                    shove[i] = normalizesafe(dir, k.push) * (k.power * (0.5f + 0.5f * (1f - dl / reach)) * (0.75f + 0.5f * HordeMath.Hash(seed[i] + 88)));
                    stun[i] = HordeMath.StunOf(seed[i]);
                }
            }
            hit[i] = h;
        }
    }

    /// <summary>Counts the zombies close around each car.</summary>
    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
    public struct CarSwarmJob : IJobParallelFor
    {
        public int count;
        public float reach;
        [ReadOnly] public NativeArray<float4> cars;
        [ReadOnly] public NativeArray<float2> pos;
        [WriteOnly] public NativeArray<int> swarm;

        public void Execute(int c)
        {
            float4 car = cars[c];
            int n = 0;
            for (int i = 0; i < count; i++)
            {
                if (distancesq(pos[i], HordeMath.ClosestOnSegment(pos[i], car.xy, car.zw)) < reach * reach) n++;
            }
            swarm[c] = n;
        }
    }

    /// <summary>Gives every zombie a place in the draw range of its colour, so each colour is one instanced draw.</summary>
    [BurstCompile]
    public struct SlotJob : IJob
    {
        public int count;
        public int stride;
        [ReadOnly] public NativeArray<byte> look;
        [WriteOnly] public NativeArray<int> slot;
        public NativeArray<int> perVariant;

        public void Execute()
        {
            for (int v = 0; v < perVariant.Length; v++) perVariant[v] = 0;
            for (int i = 0; i < count; i++)
            {
                int v = look[i];
                slot[i] = v * stride + perVariant[v];
                perVariant[v] = perVariant[v] + 1;
            }
        }
    }

    /// <summary>
    /// Turns positions into draw matrices: smooths the small jitter of a packed crowd and adds the shamble (bob, side-to-side
    /// rock, forward lean), the hop and fall of those who were hit, and the jumping of a horde that has won. Also places the blob
    /// shadow under every zombie. Every pose glides into the next one: a zombie that stops hammering, falls over or starts to
    /// jump must never change in a single frame, because hundreds of them do it at the same moment.
    /// </summary>
    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
    public struct HordeMatrixJob : IJobParallelFor
    {
        public float dt;
        public float time;
        public float zombieSpeed;
        public float smoothing;
        public int leaderIndex;
        /// <summary>Seconds since they started to jump for joy, and how long nobody stops. Below zero = they do not.</summary>
        public float cheerAge;
        public float cheerFor;
        [ReadOnly] public NativeArray<float2> pos;
        [ReadOnly] public NativeArray<float2> vel;
        [ReadOnly] public NativeArray<float> heading;
        [ReadOnly] public NativeArray<float> height;
        [ReadOnly] public NativeArray<float> stun;
        [ReadOnly] public NativeArray<int> seed;
        [ReadOnly] public NativeArray<int> slot;
        public NativeArray<float2> renderPos;
        public NativeArray<float> phase;
        /// <summary>What is shown right now, gliding: walking speed, 0..1 hammering, 0..1 lying down.</summary>
        public NativeArray<float> pace;
        public NativeArray<float> busy;
        public NativeArray<float> lie;
        /// <summary>1 = there. Less: still on its way out of the ground, 0 = begins to show.</summary>
        public NativeArray<float> born;
        [NativeDisableParallelForRestriction] [WriteOnly] public NativeArray<Matrix4x4> matrices;
        [WriteOnly] public NativeArray<Matrix4x4> blobs;
        /// <summary>1 = real characters with moves of their own (see HordeActor), 0 = the stand-ins, which can only sway and tip over.</summary>
        public byte figures;
        /// <summary>Where every move is in the pictures: x = first row, y = how far it goes, z = seconds.</summary>
        [ReadOnly] public NativeArray<float4> spans;
        /// <summary>x = the move he does now, y = the one before, z = 0..1 how far he has glided from that one into this one.</summary>
        public NativeArray<float4> acts;
        /// <summary>For the shader: the rows of the two moments to mix, and how much of the second one.</summary>
        [NativeDisableParallelForRestriction] [WriteOnly] public NativeArray<float4> rows;

        const float Idle = 0f, Walk = 1f, Run = 2f, Act = 3f, Fall = 4f;

        public static float SizeOf(int seed)
        {
            return 0.9f + 0.26f * HordeMath.Hash(seed);
        }

        public void Execute(int i)
        {
            float2 target = pos[i];
            float2 rp = renderPos[i];
            if (distancesq(rp, target) > 9f) rp = target;
            else rp = lerp(rp, target, 1f - exp(-smoothing * dt));
            renderPos[i] = rp;

            float up = height[i];
            float down = stun[i];
            float speed = lerp(pace[i], up > 0.1f ? max(length(vel[i]), 3f) : length(vel[i]), 1f - exp(-9f * dt)); // busy climbing or hammering
            pace[i] = speed;
            float hammer = Towards(busy[i], up > 0.1f ? 1f : 0f, 4f * dt);
            busy[i] = hammer;
            float move = saturate(speed / 2.5f);
            float ph = phase[i] + (1.2f + speed * 2.1f) * dt;
            if (ph > 6283.185f) ph -= 6283.185f;
            phase[i] = ph;

            float s = sin(ph);
            float own = figures != 0 ? 0f : 1f; // a character brings all of this with him
            float bob = abs(s) * 0.09f * move * own;
            float roll = s * (0.035f + 0.14f * move) * (0.3f + 0.7f * own);
            float lean = (0.06f + 0.2f * saturate(speed / zombieSpeed) + 0.55f * hammer * max(0f, sin(ph * 0.63f))) * own; // hammering with both arms
            float size = i == leaderIndex ? 0f : SizeOf(seed[i]); // the leader is a real object, drawn by HordeManager

            // out of the ground: first the hands, then the rest
            float there = min(born[i] + dt * 2.2f, 1f);
            born[i] = there;
            float shown = smoothstep(0f, 1f, there);

            // knocked down: over backwards, flat on the back for a moment, and up again. A heavy knock throws it through the air first
            float want = 0f, arc = 0f;
            if (down > 0f && there >= 1f)
            {
                float total = HordeMath.StunOf(seed[i]);
                float fly = saturate((total - down) / 0.6f);
                want = smoothstep(0f, 0.35f, down) * saturate(fly * 1.6f);
                arc = 4f * fly * (1f - fly) * (0.8f + 2.1f * HordeMath.Hash(seed[i] + 3));
            }
            float flat = Towards(lie[i], want, 5.5f * dt);
            lie[i] = flat;
            lean = lerp(lean, -1.45f * own, flat);
            roll *= 1f - flat;
            bob = bob * (1f - flat) + arc + 0.17f * flat * own;

            // joy: everybody starts when he feels like it, from the ground, and finishes the jump he is in
            float joy = cheerAge - 0.5f * HordeMath.Hash(seed[i] + 61);
            const float Hop = 0.37f;
            if (joy > 0f && floor(joy / Hop) * Hop < cheerFor) bob += (0.35f + 0.35f * HordeMath.Hash(seed[i] + 62)) * abs(sin(joy * (PI / Hop))) * (1f - flat) * (1f - hammer) * shown;

            if (figures != 0)
            {
                float4 a = acts[i];
                float next = flat > 0.03f ? Fall : (hammer > 0.4f ? Act : (speed > (a.x == Run ? 2.3f : 3.1f) ? Run : (speed > (a.x == Walk ? 0.35f : 0.7f) ? Walk : Idle)));
                a.z = min(a.z + dt * (a.x == Fall ? 10f : 6f), 1f);
                if (next != a.x && a.z >= 1f) a = float4(next, a.x, 0f, 0f); // only from one finished pose to the next, so nothing ever jumps
                acts[i] = a;
                rows[slot[i]] = float4(Row(a.y, ph, flat, i), Row(a.x, ph, flat, i), smoothstep(0f, 1f, a.z), 0f);
            }

            size *= shown;
            Unity.Mathematics.quaternion q = mul(Unity.Mathematics.quaternion.RotateY(heading[i]), mul(Unity.Mathematics.quaternion.RotateX(lean), Unity.Mathematics.quaternion.RotateZ(roll)));
            Unity.Mathematics.float4x4 m = Unity.Mathematics.float4x4.TRS(float3(rp.x, bob + up - 0.9f * (1f - shown), rp.y), q, float3(size, size, size));
            matrices[slot[i]] = m;
            // the dark disc belongs to the ground: it shrinks as soon as they leave it, and there is none on a wall or a roof
            size *= saturate(1f - up * 2.5f) * (1f - 0.35f * saturate(bob));
            Unity.Mathematics.float4x4 b = Unity.Mathematics.float4x4.TRS(float3(rp.x, 0.03f, rp.y), Unity.Mathematics.quaternion.identity, float3(size, size, size));
            blobs[i] = b;
        }

        /// <summary>The row of the moment he is in: steps go with his speed, the fall with how far he is down, the rest with the clock.</summary>
        float Row(float move, float ph, float flat, int i)
        {
            float4 span = spans[(int)move];
            float part;
            if (move == Fall) part = flat;
            else if (move == Walk || move == Run) part = frac(ph * (1f / (2f * PI)));
            else part = frac(time / span.z * (0.85f + 0.3f * HordeMath.Hash(seed[i] + 303)) + HordeMath.Hash(seed[i] + 301));
            return span.x + span.y * part;
        }

        static float Towards(float value, float want, float step)
        {
            return value + clamp(want - value, -step, step);
        }
    }

    /// <summary>What a kind of human can do. 0 = civilian, 1 = police, 2 = soldier with a rifle, 3 = soldier with a bazooka.</summary>
    public struct HumanStats
    {
        /// <summary>How far he shoots.</summary>
        public float range;
        /// <summary>A zombie closer than this makes him run.</summary>
        public float flee;
        /// <summary>Share of them that runs at all; the others stand their ground.</summary>
        public float fleeShare;
        public float walk;
        public float run;
    }

    /// <summary>
    /// The people. Civilians stroll about and run from any zombie that comes close. Policemen and soldiers go after the horde (or
    /// keep their post), stop to shoot when somebody is in range, and most of them back off when the horde gets close. Whoever a
    /// zombie touches is marked as caught; HordeManager turns them into zombies after the jobs are done.
    /// </summary>
    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
    public struct HumanJob : IJobParallelFor
    {
        public float dt;
        public float time;
        public int frame;
        public HordeGrid grid;
        [ReadOnly] public NativeArray<float> distance;
        /// <summary>Ways to the horde, the same ones its stragglers use.</summary>
        [ReadOnly] public NativeArray<byte> flow;
        public float2 hashOrigin;
        public float hashInvCell;
        public int hashWidth;
        public int hashHeight;
        [ReadOnly] public NativeArray<int> cellStart;
        [ReadOnly] public NativeArray<int> sorted;
        [ReadOnly] public NativeArray<float2> zombiePos;
        public int zombieCount;
        /// <summary>Circle that holds the whole horde: outside it nobody has to look for zombies.</summary>
        public float2 hordeMiddle;
        public float hordeRadius;
        [ReadOnly] public NativeArray<HumanStats> stats;
        /// <summary>255 = nobody.</summary>
        [ReadOnly] public NativeArray<byte> kind;
        [ReadOnly] public NativeArray<float2> home;
        /// <summary>1 = goes after the horde, 0 = keeps his post.</summary>
        [ReadOnly] public NativeArray<byte> hunts;
        [ReadOnly] public NativeArray<float2> posIn;
        [ReadOnly] public NativeArray<float> headingIn;
        [WriteOnly] public NativeArray<float2> posOut;
        [WriteOnly] public NativeArray<float> headingOut;
        [WriteOnly] public NativeArray<byte> caught;
        /// <summary>xy = where to shoot, z = 1 when there is something to shoot at.</summary>
        public NativeArray<float3> aim;
        /// <summary>Seconds he goes on running after the last scare.</summary>
        public NativeArray<float> fright;
        public int firstSoldier;
        public int total;
        [ReadOnly] public NativeArray<float4> cars;
        public int carCount;
        public float carRadius;
        public float infectRadius;
        public float radius;
        public float2 boundsMin;
        public float2 boundsMax;

        public void Execute(int i)
        {
            float2 p = posIn[i];
            float hd = headingIn[i];
            byte k = kind[i];
            if (k == 255)
            {
                posOut[i] = p;
                headingOut[i] = hd;
                caught[i] = 0;
                aim[i] = default(float3);
                return;
            }
            HumanStats me = stats[k];

            // every zombie in sight pushes him away, the close ones hardest
            float look = max(me.flee, infectRadius);
            float2 away = float2(0f, 0f);
            float nearest = look;
            float toHorde = length(hordeMiddle - p) - hordeRadius;
            if (toHorde < look + 1f)
            {
                int cells = (int)ceil(look * hashInvCell);
                int2 hc = clamp((int2)floor((p - hashOrigin) * hashInvCell), int2(0, 0), int2(hashWidth - 1, hashHeight - 1));
                for (int y = max(hc.y - cells, 0); y <= min(hc.y + cells, hashHeight - 1); y++)
                {
                    for (int x = max(hc.x - cells, 0); x <= min(hc.x + cells, hashWidth - 1); x++)
                    {
                        int c = y * hashWidth + x;
                        int end = cellStart[c + 1];
                        for (int s = cellStart[c]; s < end; s++)
                        {
                            float2 d = p - zombiePos[sorted[s]];
                            float dl = length(d);
                            if (dl >= look) continue;
                            away += d / max(dl * dl, 0.01f);
                            nearest = min(nearest, dl);
                        }
                    }
                }
            }
            caught[i] = (byte)(nearest < infectRadius ? 1 : 0);

            float scared = max(0f, fright[i] - dt);
            if (nearest < look && HordeMath.Hash(i * 13 + 5) < me.fleeShare) scared = 0.9f + 0.9f * HordeMath.Hash(i + 211);
            fright[i] = scared;

            float2 forward = float2(sin(hd), cos(hd));
            float2 dir = forward;
            float speed = 0f;
            float turnRate = 8f;
            if (scared > 0f)
            {
                if (nearest < look) dir = normalizesafe(away, forward);
                speed = me.run;
                aim[i] = default(float3);
            }
            else if (k != 0)
            {
                float3 best = aim[i];
                if (((i + frame) & 3) == 0)
                {
                    best = default(float3);
                    float bestScore = me.range * me.range;
                    for (int z = 0; toHorde < me.range && z < zombieCount; z++)
                    {
                        float d2 = distancesq(zombiePos[z], p);
                        if (d2 >= me.range * me.range) continue;
                        // everybody has his own favourites, so they do not all shoot at the same one
                        float score = d2 * (0.5f + 0.5f * HordeMath.Hash2((uint)z, (uint)i));
                        if (score < bestScore && HordeMath.Sees(grid, distance, p, zombiePos[z], 0.05f))
                        {
                            bestScore = score;
                            best = float3(zombiePos[z], 1f);
                        }
                    }
                    aim[i] = best;
                }
                if (best.z > 0.5f)
                {
                    dir = normalizesafe(best.xy - p, forward);
                    turnRate = 14f;
                }
                else if (hunts[i] != 0)
                {
                    dir = HordeMath.SampleFlow(grid, flow, p);
                    if (lengthsq(dir) < 0.01f) dir = normalizesafe(hordeMiddle - p, forward);
                    speed = me.walk;
                }
                else if (distancesq(home[i], p) > 1f)
                {
                    dir = normalizesafe(home[i] - p, forward);
                    speed = me.walk;
                }
            }
            else
            {
                // stroll: drift left or right for a couple of seconds, now and then stand still
                uint slot = (uint)(time * 0.5f + HordeMath.Hash(i + 5) * 8f);
                float turn = (HordeMath.Hash2((uint)i + 1000u, slot) - 0.5f) * 2.4f;
                float a = hd + turn * dt;
                dir = float2(sin(a), cos(a));
                speed = HordeMath.Hash2((uint)i + 2000u, slot) < 0.3f ? 0f : me.walk;
            }

            if (speed > 0.01f)
            {
                // look a step ahead and turn away from walls
                float3 ahead = grid.SampleDistance(distance, p + dir * 1.2f);
                if (ahead.x < radius + 0.5f) dir = normalizesafe(dir + normalizesafe(ahead.yz) * 1.5f, dir);
            }

            float2 pn = p + dir * speed * dt;
            for (int j = firstSoldier; k != 0 && j < total; j++)
            {
                if (j == i || kind[j] == 255) continue;
                float2 d = pn - posIn[j];
                float dl = length(d);
                if (dl < 1.1f && dl > 0.001f) pn += d / dl * ((1.1f - dl) * 0.4f);
            }
            for (int c = 0; c < carCount; c++)
            {
                float4 car = cars[c];
                float2 d = pn - HordeMath.ClosestOnSegment(pn, car.xy, car.zw);
                float dl = length(d);
                float need = carRadius + radius;
                if (dl < need && dl > 0.0001f) pn += d / dl * min(need - dl, 0.4f);
            }
            for (int it = 0; it < 2; it++)
            {
                float3 s = grid.SampleDistance(distance, pn);
                float pen = radius - s.x;
                float nl = length(s.yz);
                if (pen <= 0f || nl < 0.0001f) break;
                pn += s.yz / nl * min(pen, 0.5f);
            }
            pn = clamp(pn, boundsMin, boundsMax);

            float want = atan2(dir.x, dir.y);
            float diff = want - hd;
            diff -= round(diff / (2f * PI)) * 2f * PI;
            hd += diff * (1f - exp(-turnRate * dt));
            posOut[i] = pn;
            headingOut[i] = hd;
        }
    }
}

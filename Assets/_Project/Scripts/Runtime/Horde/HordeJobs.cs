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
        /// <summary>Stop once everything within this walking cost is known (20 per metre), the far side of the map does not matter.</summary>
        public int maxCost;
        [ReadOnly] public NativeArray<byte> blocked;
        [ReadOnly] public NativeArray<float> distance;
        public NativeArray<int> cost;
        public NativeArray<byte> flow;

        public void Execute()
        {
            int w = grid.width, h = grid.height, n = w * h;
            for (int i = 0; i < n; i++)
            {
                cost[i] = int.MaxValue;
                flow[i] = 255;
            }

            int start = FindFree(grid.CellOf(target));
            if (start < 0) return;

            var heap = new NativeList<long>(4096, Allocator.Temp);
            cost[start] = 0;
            Push(ref heap, (uint)start);
            while (heap.Length > 0)
            {
                long top = Pop(ref heap);
                int ci = (int)(top & 0xffffffffL);
                int cc = (int)(top >> 32);
                if (cc > cost[ci]) continue;
                if (cc > maxCost) break;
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
                    if (nc < cost[ni])
                    {
                        cost[ni] = nc;
                        flow[ni] = (byte)((k + 4) & 7);
                        Push(ref heap, ((long)nc << 32) | (uint)ni);
                    }
                }
            }
            heap.Dispose();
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

        static void Push(ref NativeList<long> heap, long v)
        {
            heap.Add(v);
            int i = heap.Length - 1;
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                if (heap[p] <= v) break;
                heap[i] = heap[p];
                i = p;
            }
            heap[i] = v;
        }

        static long Pop(ref NativeList<long> heap)
        {
            long top = heap[0];
            int last = heap.Length - 1;
            long v = heap[last];
            heap.ResizeUninitialized(last);
            if (last > 0)
            {
                int i = 0;
                while (true)
                {
                    int c = 2 * i + 1;
                    if (c >= last) break;
                    if (c + 1 < last && heap[c + 1] < heap[c]) c++;
                    if (heap[c] >= v) break;
                    heap[i] = heap[c];
                    i = c;
                }
                heap[i] = v;
            }
            return top;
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
        // HOUSE DEMO
        public HouseShape house;
        [ReadOnly] public NativeArray<float> heightIn;
        [WriteOnly] public NativeArray<float> heightOut;
        public float2 boundsMin;
        public float2 boundsMax;

        public void Execute(int i)
        {
            float2 p = posIn[i];
            float2 v = velIn[i];
            bool leader = i == leaderIndex;

            float2 wish;
            float accel;
            float push = 0f;
            float reach = 0f;
            float settled = leader ? 0f : calm[i];
            float height = heightIn[i]; // HOUSE DEMO
            bool climber = false;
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
                float dist = length(to);
                float2 dir = float2(0f, 0f);
                if (dist > 0.01f && dist > pack * 0.79f)
                {
                    if (dist < t.sightRange && Sees(p, target, dist)) dir = to / dist;
                    else
                    {
                        dir = a ? SampleFlow(flowA, p) : SampleFlow(flowB, p);
                        if (lengthsq(dir) < 0.01f) dir = to / dist;
                    }
                }

                // outside the pack: run for the target. inside: just drift along with the leader.
                float seek = smoothstep(pack * 0.8f, pack * 1.2f + 0.5f, dist);
                float far = saturate((dist - pack * 1.5f) / (pack + 2f));
                float speed = t.zombieSpeed * speedMul[i] * (1f + t.catchUp * far);
                push = speed * seek;
                reach = dist / max(pack, 1f);
                wish = dir * (push * (1f - settled)) + leaderVel * t.follow * (1f - seek);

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
                    bool keep = c >= 0 && c < civCount && civKind[c] != 255 && dist < pack + t.chaseLeash + 4f;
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
                else if (civCount > 0 && ((i + frame) & 3) == 0 && dist < pack + t.chaseLeash)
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

                // HOUSE DEMO: the horde throws itself at the house. Everybody picks a place on the roof and a new one every other
                // second, so the mass keeps seething. When it is called off they let go one after the other, not all at once.
                bool onIt = house.attack != 0 || house.released < HordeMath.Hash(seed[i] + 5) * 0.6f;
                if (onIt && house.standing != 0 && (timer <= 0f || height > 0.05f) && house.Outside(p) < house.reach)
                {
                    climber = HordeMath.Hash(seed[i] + 77) < house.climbers;
                    uint turn = (uint)(time / (1.3f + 1.3f * HordeMath.Hash(seed[i] + 31)) + HordeMath.Hash(seed[i] + 19) * 8f);
                    float2 spot = house.centre + (float2(HordeMath.Hash2((uint)seed[i] + 201u, turn), HordeMath.Hash2((uint)seed[i] + 409u, turn)) * 2f - 1f) * house.half * 0.94f;
                    float2 go = spot - p;
                    float left = length(go);
                    wish = go / max(left, 0.01f) * (t.zombieSpeed * speedMul[i] * (height > house.wall - 0.3f ? 0.6f : house.rush) * saturate(left / 0.5f));
                    settled = 0f;
                }
                accel = t.zombieAccel;
            }
            v = lerp(v, wish, 1f - exp(-accel * dt));

            // neighbours: hard cores push apart, the soft ring around them only nudges
            float2 hard = float2(0f, 0f);
            float2 soft = float2(0f, 0f);
            float hardReach = t.radius * 2f;
            float softReach = t.softRadius * 2f;
            float softBand = max(softReach - hardReach, 0.001f);
            int2 hc = clamp((int2)floor((p - hashOrigin) * hashInvCell), int2(0, 0), int2(hashWidth - 1, hashHeight - 1));
            for (int y = max(hc.y - 1, 0); y <= min(hc.y + 1, hashHeight - 1); y++)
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
                        if (house.present != 0 && abs(heightIn[j] - height) > 0.55f) continue; // HOUSE DEMO: one above the other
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

            float2 pn = p + (v + soft * t.spreadSpeed) * dt + hard * t.pushStiffness;

            // cars shove aside whoever they do not run over
            for (int c = 0; c < carCount; c++)
            {
                float4 car = cars[c];
                float2 d = pn - HordeMath.ClosestOnSegment(pn, car.xy, car.zw);
                float dl = length(d);
                float need = carRadius + t.radius;
                if (dl < need && dl > 0.0001f) pn += d / dl * min(need - dl, 0.35f);
            }

            // HOUSE DEMO: up the wall, on to the roof, and down again
            bool atHouse = false;
            if (house.present != 0)
            {
                float outside = house.Outside(pn);
                if (house.standing != 0 && outside < house.ramp + 0.6f)
                {
                    atHouse = outside < 1f;
                    float skin = t.radius * 0.8f;
                    if (outside < 0.05f && height > house.wall - 0.3f)
                    {
                        float roof = house.RoofAt(pn);
                        height += clamp(roof - height, -12f * dt, 5f * dt);
                    }
                    else
                    {
                        float climb = (2.6f + 2.2f * HordeMath.Hash(seed[i] + 13)) * house.rush * dt;
                        bool touching = outside < skin + 0.12f;
                        if (climber && touching) height = min(height + climb, house.wall + 0.1f);
                        else
                        {
                            // the heap: in front of the wall they climb over each other, in layers, higher the closer they get
                            float heap = 0f;
                            if (climber && outside < house.ramp) heap = min(floor(HordeMath.Hash(seed[i] + 57) * 5f) * 0.72f, house.wall * house.pile * (1f - outside / house.ramp));
                            height = height < heap ? min(height + climb * 1.5f, heap) : max(heap, height - 8f * dt);
                        }
                        // not high enough yet: stay outside, against the wall
                        if (outside < skin && height < house.wall - 0.15f) pn = house.PushOut(pn, skin);
                    }
                }
                else height = max(0f, height - 8f * dt);
            }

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
            float2 face = leader ? v : lerp(moved, v, 0.5f);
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

        bool Sees(float2 a, float2 b, float dist)
        {
            return HordeMath.Sees(grid, distance, a, b, t.radius * 0.7f);
        }

        float2 SampleFlow(NativeArray<byte> flow, float2 p)
        {
            float2 u = (p - grid.origin) / grid.cell - 0.5f;
            u = clamp(u, float2(0f, 0f), float2(grid.width - 1.001f, grid.height - 1.001f));
            int2 c = (int2)floor(u);
            float2 f = u - c;
            int i = c.y * grid.width + c.x;
            float2 sum = float2(0f, 0f);
            byte k = flow[i];
            if (k != 255) sum += HordeMath.Dir8f(k) * ((1f - f.x) * (1f - f.y));
            k = flow[i + 1];
            if (k != 255) sum += HordeMath.Dir8f(k) * (f.x * (1f - f.y));
            k = flow[i + grid.width];
            if (k != 255) sum += HordeMath.Dir8f(k) * ((1f - f.x) * f.y);
            k = flow[i + grid.width + 1];
            if (k != 255) sum += HordeMath.Dir8f(k) * (f.x * f.y);
            return normalizesafe(sum);
        }
    }

    // HOUSE DEMO
    /// <summary>A straight-standing house with a gable roof, the ridge along x. Filled in by HordeHouse.</summary>
    public struct HouseShape
    {
        public byte present;
        public byte standing;
        public byte attack;
        public float2 centre;
        public float2 half;
        public float wall;
        public float rise;
        public float reach;
        /// <summary>Share of the zombies that climb; the rest hammer at the walls.</summary>
        public float climbers;
        /// <summary>How high the heap in front of the walls is, 0..1 of the wall, and how far out it starts, in metres.</summary>
        public float pile;
        public float ramp;
        /// <summary>Speed of the assault, 1 = normal.</summary>
        public float rush;
        /// <summary>Seconds since the attack was called off.</summary>
        public float released;

        /// <summary>Metres outside the walls, negative inside.</summary>
        public float Outside(float2 p)
        {
            float2 q = abs(p - centre) - half;
            return max(q.x, q.y) > 0f ? length(max(q, 0f)) : max(q.x, q.y);
        }

        public float RoofAt(float2 p)
        {
            return wall + rise * saturate(1f - abs(p.y - centre.y) / half.y);
        }

        public float2 PushOut(float2 p, float keep)
        {
            float2 d = p - centre;
            float2 q = abs(d) - half;
            if (q.x > q.y) d.x = (d.x < 0f ? -1f : 1f) * (half.x + keep);
            else d.y = (d.y < 0f ? -1f : 1f) * (half.y + keep);
            return centre + d;
        }
    }

    /// <summary>Middle and size of the horde, for the camera and the steering.</summary>
    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
    public struct HordeStatsJob : IJob
    {
        public int count;
        public float2 focus;
        public float near;
        public HouseShape house;
        [ReadOnly] public NativeArray<float2> pos;
        [ReadOnly] public NativeArray<float> height;
        /// <summary>0 = middle, 1 = middle of the main body, 2 = (typical, largest) distance from the middle, 3 = (zombies on the house, 0).</summary>
        [WriteOnly] public NativeArray<float2> result;

        public void Execute()
        {
            float2 sum = float2(0f, 0f), coreSum = float2(0f, 0f);
            int inCore = 0, onHouse = 0;
            for (int i = 0; i < count; i++)
            {
                sum += pos[i];
                if (distancesq(pos[i], focus) <= near * near)
                {
                    coreSum += pos[i];
                    inCore++;
                }
                if (house.attack != 0 && (height[i] > 0.3f || house.Outside(pos[i]) < 0.7f)) onHouse++;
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
            result[1] = inCore > 0 ? coreSum / inCore : middle;
            result[2] = float2(sqrt(sq / max(count, 1)), sqrt(largest));
            result[3] = float2(onHouse, 0f);
        }
    }

    /// <summary>Something that kills zombies this frame: a capsule from a to b (the same point = a circle).</summary>
    public struct HitShape
    {
        public float2 a;
        public float2 b;
        public float radius;
        public float power;
        public float2 push;
    }

    /// <summary>Marks every zombie that one of the hit shapes touches. 0 = fine, otherwise the shape's number + 1.</summary>
    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
    public struct HitJob : IJobParallelFor
    {
        public int shapeCount;
        public int immune;
        [ReadOnly] public NativeArray<HitShape> shapes;
        [ReadOnly] public NativeArray<float2> pos;
        [WriteOnly] public NativeArray<byte> hit;

        public void Execute(int i)
        {
            byte h = 0;
            if (i != immune)
            {
                float2 p = pos[i];
                for (int s = 0; s < shapeCount; s++)
                {
                    HitShape k = shapes[s];
                    if (distancesq(p, HordeMath.ClosestOnSegment(p, k.a, k.b)) < k.radius * k.radius)
                    {
                        h = (byte)(s + 1);
                        break;
                    }
                }
            }
            hit[i] = h;
        }
    }

    /// <summary>Counts the zombies hanging on each car.</summary>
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
    /// rock, forward lean). Also places the blob shadow under every zombie.
    /// </summary>
    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
    public struct HordeMatrixJob : IJobParallelFor
    {
        public float dt;
        public float zombieSpeed;
        public float smoothing;
        public int leaderIndex;
        [ReadOnly] public NativeArray<float2> pos;
        [ReadOnly] public NativeArray<float2> vel;
        [ReadOnly] public NativeArray<float> heading;
        [ReadOnly] public NativeArray<float> height;
        [ReadOnly] public NativeArray<int> seed;
        [ReadOnly] public NativeArray<int> slot;
        public NativeArray<float2> renderPos;
        public NativeArray<float> phase;
        [NativeDisableParallelForRestriction] [WriteOnly] public NativeArray<Matrix4x4> matrices;
        [WriteOnly] public NativeArray<Matrix4x4> blobs;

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

            float speed = length(vel[i]);
            float up = height[i];
            if (up > 0.1f) speed = max(speed, 3f); // busy on the house
            float move = saturate(speed / 2.5f);
            float ph = phase[i] + (1.2f + speed * 2.1f) * dt;
            if (ph > 6283.185f) ph -= 6283.185f;
            phase[i] = ph;

            float s = sin(ph);
            float bob = abs(s) * 0.09f * move;
            float roll = s * (0.035f + 0.14f * move);
            float lean = 0.06f + 0.2f * saturate(speed / zombieSpeed);
            if (up > 0.1f) lean += 0.55f * max(0f, sin(ph * 0.63f)); // HOUSE DEMO: hammering with both arms
            float size = i == leaderIndex ? 0f : SizeOf(seed[i]); // the leader is a real object, drawn by HordeManager

            Unity.Mathematics.quaternion q = mul(Unity.Mathematics.quaternion.RotateY(heading[i]), mul(Unity.Mathematics.quaternion.RotateX(lean), Unity.Mathematics.quaternion.RotateZ(roll)));
            Unity.Mathematics.float4x4 m = Unity.Mathematics.float4x4.TRS(float3(rp.x, bob + up, rp.y), q, float3(size, size, size));
            matrices[slot[i]] = m;
            Unity.Mathematics.float4x4 b = Unity.Mathematics.float4x4.TRS(float3(rp.x, 0.03f + up, rp.y), Unity.Mathematics.quaternion.identity, float3(size, size, size));
            blobs[i] = b;
        }
    }

    /// <summary>
    /// The people. Civilians stroll about and run from any zombie that comes close. Soldiers hold their post and pick a zombie
    /// to shoot at. Whoever a zombie touches is marked as caught; HordeManager turns them into zombies after the jobs are done.
    /// </summary>
    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
    public struct CivilianJob : IJobParallelFor
    {
        public float dt;
        public float time;
        public int frame;
        public HordeGrid grid;
        [ReadOnly] public NativeArray<float> distance;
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
        /// <summary>255 = nobody, 0 = civilian, 1 = gun, 2 = bazooka.</summary>
        [ReadOnly] public NativeArray<byte> kind;
        [ReadOnly] public NativeArray<float2> posIn;
        [ReadOnly] public NativeArray<float> headingIn;
        [WriteOnly] public NativeArray<float2> posOut;
        [WriteOnly] public NativeArray<float> headingOut;
        [WriteOnly] public NativeArray<byte> caught;
        /// <summary>Soldiers: xy = where to shoot, z = 1 when there is something to shoot at.</summary>
        public NativeArray<float3> aim;
        public float walkSpeed;
        public float runSpeed;
        public float fearRadius;
        public float infectRadius;
        public float gunRange;
        public float bazookaRange;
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

            // every zombie in sight pushes a civilian away, the close ones hardest
            float look = k == 0 ? fearRadius : infectRadius;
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

            if (k != 0)
            {
                float range = k == 1 ? gunRange : bazookaRange;
                float3 best = aim[i];
                if (((i + frame) & 3) == 0)
                {
                    best = default(float3);
                    float bestScore = range * range;
                    for (int z = 0; toHorde < range && z < zombieCount; z++)
                    {
                        float d2 = distancesq(zombiePos[z], p);
                        if (d2 >= range * range) continue;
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
                    float2 to = best.xy - p;
                    float turnTo = atan2(to.x, to.y) - hd;
                    turnTo -= round(turnTo / (2f * PI)) * 2f * PI;
                    hd += turnTo * (1f - exp(-14f * dt));
                }
                posOut[i] = p;
                headingOut[i] = hd;
                return;
            }

            float2 forward = float2(sin(hd), cos(hd));
            float2 dir;
            float speed;
            if (nearest < fearRadius)
            {
                dir = normalizesafe(away, forward);
                speed = runSpeed;
            }
            else
            {
                // stroll: drift left or right for a couple of seconds, now and then stand still
                uint slot = (uint)(time * 0.5f + HordeMath.Hash(i + 5) * 8f);
                float turn = (HordeMath.Hash2((uint)i + 1000u, slot) - 0.5f) * 2.4f;
                float a = hd + turn * dt;
                dir = float2(sin(a), cos(a));
                speed = HordeMath.Hash2((uint)i + 2000u, slot) < 0.3f ? 0f : walkSpeed;
            }

            // look a step ahead and turn away from walls
            float3 ahead = grid.SampleDistance(distance, p + dir * 1.2f);
            if (ahead.x < radius + 0.5f) dir = normalizesafe(dir + normalizesafe(ahead.yz) * 1.5f, dir);

            float2 pn = p + dir * speed * dt;
            for (int it = 0; it < 2; it++)
            {
                float3 s = grid.SampleDistance(distance, pn);
                float pen = radius - s.x;
                float nl = length(s.yz);
                if (pen <= 0f || nl < 0.0001f) break;
                pn += s.yz / nl * pen;
            }
            pn = clamp(pn, boundsMin, boundsMax);

            if (speed > 0.01f)
            {
                float want = atan2(dir.x, dir.y);
                float diff = want - hd;
                diff -= round(diff / (2f * PI)) * 2f * PI;
                hd += diff * (1f - exp(-8f * dt));
            }
            posOut[i] = pn;
            headingOut[i] = hd;
        }
    }
}

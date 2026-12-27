using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>Tiny prefab pool. Spawn/Despawn instead of Instantiate/Destroy for bullets and effects.</summary>
    public class Pool : MonoBehaviour
    {
        static Pool instance;
        readonly Dictionary<GameObject, Stack<GameObject>> free = new Dictionary<GameObject, Stack<GameObject>>();
        readonly Dictionary<GameObject, GameObject> prefabOf = new Dictionary<GameObject, GameObject>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            instance = null;
        }

        static Pool Instance
        {
            get
            {
                if (instance == null)
                {
                    var go = new GameObject("[Pool]");
                    instance = go.AddComponent<Pool>();
                }
                return instance;
            }
        }

        public static GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            if (prefab == null) return null;
            Pool p = Instance;
            Stack<GameObject> stack;
            GameObject go = null;
            if (p.free.TryGetValue(prefab, out stack))
            {
                while (stack.Count > 0 && go == null) go = stack.Pop();
            }
            if (go == null)
            {
                go = Instantiate(prefab, position, rotation, p.transform);
                p.prefabOf[go] = prefab;
            }
            else
            {
                go.transform.SetPositionAndRotation(position, rotation);
            }
            go.SetActive(true);
            return go;
        }

        public static void Despawn(GameObject go)
        {
            if (go == null || instance == null) return;
            GameObject prefab;
            if (!instance.prefabOf.TryGetValue(go, out prefab))
            {
                Destroy(go);
                return;
            }
            if (!go.activeSelf) return;
            go.SetActive(false);
            Stack<GameObject> stack;
            if (!instance.free.TryGetValue(prefab, out stack))
            {
                stack = new Stack<GameObject>();
                instance.free[prefab] = stack;
            }
            stack.Push(go);
        }

        public static void Despawn(GameObject go, float delay)
        {
            if (go == null) return;
            Instance.StartCoroutine(Instance.DespawnLater(go, delay));
        }

        IEnumerator DespawnLater(GameObject go, float delay)
        {
            yield return new WaitForSeconds(delay);
            Despawn(go);
        }
    }
}

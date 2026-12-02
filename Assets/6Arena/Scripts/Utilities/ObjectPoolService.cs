using System.Collections.Generic;
using UnityEngine;

namespace SixArena.Utilities
{
    /// <summary>
    /// Lightweight reusable GameObject pool for muzzle flashes, impact effects, and projectiles.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ObjectPoolService : MonoBehaviour
    {
        private readonly Dictionary<GameObject, Queue<GameObject>> pools = new Dictionary<GameObject, Queue<GameObject>>();

        public static ObjectPoolService Instance { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        public GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation, float autoReturnSeconds = 0f)
        {
            if (prefab == null)
                return null;

            if (!pools.TryGetValue(prefab, out Queue<GameObject> q))
            {
                q = new Queue<GameObject>();
                pools[prefab] = q;
            }

            GameObject instance = null;
            while (q.Count > 0 && instance == null)
                instance = q.Dequeue();

            if (instance == null)
                instance = Instantiate(prefab);

            instance.transform.SetPositionAndRotation(position, rotation);
            instance.SetActive(true);

            if (autoReturnSeconds > 0f)
                StartCoroutine(AutoDespawn(prefab, instance, autoReturnSeconds));

            return instance;
        }

        public void Despawn(GameObject prefab, GameObject instance)
        {
            if (instance == null)
                return;

            instance.SetActive(false);
            if (prefab != null)
            {
                if (!pools.TryGetValue(prefab, out Queue<GameObject> q))
                {
                    q = new Queue<GameObject>();
                    pools[prefab] = q;
                }
                q.Enqueue(instance);
            }
        }

        private System.Collections.IEnumerator AutoDespawn(GameObject prefab, GameObject instance, float delay)
        {
            yield return new WaitForSeconds(delay);
            Despawn(prefab, instance);
        }
    }
}

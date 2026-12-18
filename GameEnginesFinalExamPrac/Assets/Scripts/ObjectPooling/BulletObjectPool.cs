using UnityEngine;
using UnityEngine.Pool;

public class BulletObjectPool : MonoBehaviour
{
    public int maxPoolSize = 50;
    public int stackDefaultCapacity = 10;
    [SerializeField] Transform spawnPoint;
    [SerializeField] Bullet bulletPrefab;


    public IObjectPool<Bullet> Pool
    {
        get
        {
            if (_pool == null)
            {
                _pool = new ObjectPool<Bullet>(CreatedPooledItem, OnTakeFromPool,
                    OnReturnedToPool, OnDestroyPoolObject, true, stackDefaultCapacity,
                    maxPoolSize);
            }
            return _pool;
        }
    }
    private IObjectPool<Bullet> _pool;

    void Awake()
    {
        spawnPoint = transform.GetChild(0).transform;
    }

    private Bullet CreatedPooledItem()
    {
        Bullet bulletObj = Instantiate(bulletPrefab);
        bulletObj.name = "bullet";
        bulletObj.Pool = Pool;
        return bulletObj;
    }

    void OnReturnedToPool(Bullet bulletObj)
    {
        bulletObj.gameObject.SetActive(false);
    }

    void OnTakeFromPool(Bullet bulletObj)
    {
        bulletObj.gameObject.SetActive(true);
    }

    void OnDestroyPoolObject(Bullet bulletObj)
    {
        if (bulletObj != null)
            Destroy(bulletObj.gameObject);
    }


    public void Spawn()
    {
        var bullet = Pool.Get();
        bullet.transform.SetPositionAndRotation(spawnPoint.position, spawnPoint.rotation);
        
    }
}

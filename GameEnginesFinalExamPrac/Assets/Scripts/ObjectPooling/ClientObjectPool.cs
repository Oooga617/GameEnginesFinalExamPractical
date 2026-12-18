using UnityEngine;

public class ClientObjectPool : MonoBehaviour
{
    private BulletObjectPool _pool;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        _pool = GetComponent<BulletObjectPool>();
    }

    public void Spawn()
    {
        _pool.Spawn();
    }
}

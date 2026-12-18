using System.Collections;
using UnityEngine;
using UnityEngine.Pool;

public class Bullet : MonoBehaviour
{
    [SerializeField] float lifetime = 1f;
    [SerializeField] float speed = 5;

    //object pooling stuff
    public IObjectPool<Bullet> Pool { get; set; }

    bool isReleased;


    
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {

    }

    void OnEnable()
    {
        isReleased = false;
        StartCoroutine(SelfDestruct());
    }

    void OnDisable()
    {
        StopAllCoroutines();
    }
    

    IEnumerator SelfDestruct()
    {
        yield return new WaitForSeconds(lifetime);
        ReturnToPool();
    }

    void ReturnToPool()
    {
        if (isReleased) return;
        isReleased = true;
        Pool.Release(this);
    }

    private void ResetBubble()
    {
        Debug.Log("supposed to reset bubble in pool");
        ReturnToPool();
    }




    // Update is called once per frame
    void Update()
    {
        moveProjectile();
        
    }

    void moveProjectile()
    {
        transform.Translate(Vector3.up * speed * Time.deltaTime);
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (collision.gameObject.CompareTag("enemy") || collision.gameObject.CompareTag("barrier"))
        {
            Debug.Log(collision);
            ReturnToPool();
        }
    }

   
}

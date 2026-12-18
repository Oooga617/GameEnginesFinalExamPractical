using System.Collections;
using UnityEngine;

public class PlayerController : MonoBehaviour
{
    public float moveSpeedMax = 8.0f;
    public float currentSpeed { get; set; }
    public float shootCoolDown = 0.5f;

    public Rigidbody2D rb;

    private IPlayerState
        idle, move, shoot, dead;

    public PlayerStateContext _playerStateContext;

    public BulletObjectPool BulletObjPool;
    public bool hasShot = false;
    public bool isDead = false;
    bool dontGetHitByOwnBullet = false;

    void Start()
    {
        rb = GetComponent<Rigidbody2D>();
        BulletObjPool = GetComponent<BulletObjectPool>();

        _playerStateContext = new PlayerStateContext(this);
        idle = gameObject.AddComponent<PlayerIdle>();
        move = gameObject.AddComponent<PlayerMove>();
        shoot = gameObject.AddComponent<PlayerShoot>();
        dead = gameObject.AddComponent<PlayerRespawning>();
        _playerStateContext.Transition(idle);
    }

    public void goIdle()
    {
        _playerStateContext.Transition(idle);
    }

    public void goMove()
    {
        _playerStateContext.Transition(move);
    }

    public void goShoot()
    {
        if (hasShot==false)
        {
            StartCoroutine(invinceFrames());
            _playerStateContext.Transition(shoot);
            
            
            hasShot = true;
        }
            
    }

    IEnumerator invinceFrames()
    {
        dontGetHitByOwnBullet = true;
        yield return new WaitForSeconds(0.2f);
        dontGetHitByOwnBullet = false;
        yield return null;
    }

    void goRespawn()
    {
        Debug.Log("supposed to die");
        isDead = true;
        _playerStateContext.Transition(dead);
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (collision.gameObject.CompareTag("bullet"))
        {
            if (isDead==false && dontGetHitByOwnBullet == true)
            {
                goRespawn();
            }
        }
    }
}

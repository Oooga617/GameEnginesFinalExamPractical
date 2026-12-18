using UnityEngine;

public class PlayerController : MonoBehaviour
{
    public float moveSpeedMax = 8.0f;
    public float currentSpeed { get; set; }
    public float shootCoolDown = 0.5f;

    public Rigidbody2D rb;

    private IPlayerState
        idle, move, shoot;

    public PlayerStateContext _playerStateContext;

    public BulletObjectPool BulletObjPool;
    public bool hasShot = false;

    void Start()
    {
        rb = GetComponent<Rigidbody2D>();
        BulletObjPool = GetComponent<BulletObjectPool>();

        _playerStateContext = new PlayerStateContext(this);
        idle = gameObject.AddComponent<PlayerIdle>();
        move = gameObject.AddComponent<PlayerMove>();
        shoot = gameObject.AddComponent<PlayerShoot>();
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
            _playerStateContext.Transition(shoot);
            hasShot = true;
        }
            
    }
}

using UnityEngine;

public class UFOEnemy : Breakable
{
    public int pointsGive = 100;
    public string enemyTypeId;
    public float moveSpeed = 1f;
    float reversedSpeed;
    public float fireSpeed = 3f;
    float currentSpeed;
    Rigidbody2D rb;
    Vector2 moveDir;
    public EnemyData eData;
    bool isLeft = true;

    void OnEnable()
    {
        if (!rb)
            rb = GetComponent<Rigidbody2D>();
        moveDir = new Vector2(0, moveSpeed * -1);
        pointsGive = eData.pointsOnKill;
        moveSpeed = eData.moveSpeed;
        reversedSpeed = moveSpeed * -1;



    }

    protected override void OnDeath()
    {
        GameManager.Instance.addScore(pointsGive);
        this.gameObject.SetActive(false);
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if(collision.gameObject.CompareTag("barrier"))
        {
            recalculateMovement();
        }
    }



    void FixedUpdate()
    {
        //rb.AddForce(moveDir);
        rb.linearVelocityX = (currentSpeed);

    }

    void recalculateMovement()
    {
        isLeft = !isLeft;
        if (isLeft)
        {
            currentSpeed = moveSpeed;
        }
        else
        {
            currentSpeed = reversedSpeed;
        }
    }
}

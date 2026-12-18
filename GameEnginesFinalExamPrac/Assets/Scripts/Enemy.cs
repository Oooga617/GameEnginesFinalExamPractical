using UnityEngine;
using UnityEditor;

public class Enemy : Breakable
{
    public int pointsGive = 100;
    public string enemyTypeId;
    public float moveSpeed = 1f;
    public float fireSpeed = 3f;
    Rigidbody2D rb;
    Vector2 moveDir;

    public EnemyData eData;



    void OnEnable()
    {
        if (!rb)
            rb = GetComponent<Rigidbody2D>();
        moveDir = new Vector2(0, moveSpeed * -1);
        pointsGive = eData.pointsOnKill;
        moveSpeed = eData.moveSpeed;


    }

    protected override void OnDeath()
    {
        GameManager.Instance.addScore(pointsGive);
        this.gameObject.SetActive(false);
    }

    

    void FixedUpdate()
    {
        //rb.AddForce(moveDir);
        rb.linearVelocityY = (moveSpeed * -1);

    }
}

using UnityEngine;

public class Enemy : Breakable
{
    public int pointsGive = 100;
    public string enemyTypeId;
    public float moveSpeed = 2f;
    public float fireSpeed = 3f;

    protected override void OnDeath()
    {
        GameManager.Instance.addScore(pointsGive);
        this.gameObject.SetActive(false);
    }

    public void initID(string i)
    {
        enemyTypeId = i;
    }
}

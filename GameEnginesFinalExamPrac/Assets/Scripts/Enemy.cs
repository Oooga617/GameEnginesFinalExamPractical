using UnityEngine;

public class Enemy : Breakable
{
    public int pointsGive = 100;
    public string enemyTypeId;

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

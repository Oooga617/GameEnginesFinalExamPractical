using UnityEngine;

public class RegularEnemySpawner : BreakableSpawner
{
    [SerializeField] GameObject enemyObj;
    [SerializeField] string idType = "1";
    public override Breakable spawn()
    {
        //var typeData = spaceInvaders.GameData.EnemyTypes.Find(typeId);
        var enemy = Instantiate(enemyObj.GetComponent<Breakable>(), this.transform.position, Quaternion.identity);
        enemy.GetComponent<Enemy>().enemyTypeId = idType;


        enemy.GetComponent<Enemy>().moveSpeed = enemy.GetComponent<Enemy>().moveSpeed + GameManager.Instance.difficultySubtract;
        enemy.GetComponent<Enemy>().fireSpeed = enemy.GetComponent<Enemy>().fireSpeed - GameManager.Instance.difficultySubtract;

        GameManager.Instance.initEnemy(enemy.GetComponent<Enemy>());
        /*if (typeData != null)
        {
            enemy.GetComponent<Enemy>().initID(typeData.Id);
        }*/
        return enemy;
    }
}
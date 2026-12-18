using UnityEngine;

public class Type1Spawner : BreakableSpawner
{
    [SerializeField] GameObject enemyObj;
    public override Breakable spawn()
    {
        //var typeData = spaceInvaders.GameData.EnemyTypes.Find(typeId);
        var enemy = Instantiate(enemyObj.GetComponent<Breakable>(), this.transform.position, Quaternion.identity);

        /*if (typeData != null)
        {
            enemy.GetComponent<Enemy>().initID(typeData.Id);
        }*/
        return enemy;
    }
}
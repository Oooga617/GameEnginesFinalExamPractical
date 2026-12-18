using UnityEngine;

public class TypeSpecial : BreakableSpawner
{
    [SerializeField] GameObject ufoObj;
    public override Breakable spawn()
    {
        //var typeData = spaceInvaders.GameData.EnemyTypes.Find(typeId);
        var enemy = Instantiate(ufoObj.GetComponent<Breakable>(), this.transform.position, Quaternion.identity);
        enemy.GetComponent<Enemy>().enemyTypeId = "4";


        GameManager.Instance.initEnemy(enemy.GetComponent<Enemy>());
        /*if (typeData != null)
        {
            enemy.GetComponent<Enemy>().initID(typeData.Id);
        }*/
        return enemy;
    }
}
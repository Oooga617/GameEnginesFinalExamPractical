using UnityEngine;
//using Assets.GameData;

public class EnemySpawner : BreakableSpawner
{
    [SerializeField] GameObject enemyObj;
    //[SerializeField] SpaceInvadersAsset spaceInvaders;
   // [SerializeField] string typeId = "1";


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

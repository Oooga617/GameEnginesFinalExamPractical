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
        enemy.GetComponent<Enemy>().moveSpeed = enemy.GetComponent<Enemy>().moveSpeed + GameManager.Instance.difficultySubtract;
        enemy.GetComponent<Enemy>().fireSpeed = enemy.GetComponent<Enemy>().fireSpeed - GameManager.Instance.difficultySubtract;
       
        /*if (typeData != null)
        {
            enemy.GetComponent<Enemy>().initID(typeData.Id);
        }*/
        return enemy;
    }
}

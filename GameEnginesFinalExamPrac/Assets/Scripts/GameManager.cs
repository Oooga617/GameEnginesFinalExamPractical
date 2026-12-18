using UnityEngine;
using UnityEngine.InputSystem.XR;
using Assets.GameData;



public class GameManager : Singleton<GameManager>
{

    public int scoreCurrent = 0;
    bool isScoreDirty = false;
    UIManager uiManager;
    ShieldSpawner[] shieldSpawners = new ShieldSpawner[3];
    BreakableSpawner[] eSpawners = new BreakableSpawner[21];
    [SerializeField] int enemiesToKill;
    public float difficultySubtract = 0;
    [SerializeField] SIEnemies SIenemies;
    
    void OnEnable()
    {
        uiManager = GetComponent<UIManager>();
        shieldSpawners = FindObjectsByType<ShieldSpawner>(FindObjectsSortMode.None);
        eSpawners = FindObjectsByType<BreakableSpawner>(FindObjectsSortMode.None);
        if (shieldSpawners != null)
            spawnShields();
        spawnEnemies();
    }

    void spawnShields()
    {
        foreach (var i in shieldSpawners)
        {
            i.spawn();
        }
    }

    void spawnEnemies()
    {
        foreach (var i in eSpawners)
        {
            i.spawn();
            enemiesToKill++;
        }
        difficultySubtract += 0.2f;
    }

    public void addScore(int s)
    {
        scoreCurrent += s;
        isScoreDirty = true;
        enemiesToKill--;
        if (enemiesToKill <=0)
        {
            spawnEnemies();
        }
     
        
    }

    public void initEnemy(Enemy e)
    {
        string idNumber = e.enemyTypeId;
  
        var pData = SIenemies.EnemyPointsList.Find(idNumber);
        if (pData != null)
        {
            int index = int.Parse(idNumber);
           //food.initFood(pointsData.PointsGive);
            e.pointsGive = pData.PointsGiven;
        }
    }

    private void LateUpdate()
    {
        if (isScoreDirty == true)
        {
            uiManager.updateScore();
            isScoreDirty = false;
        }
    }
}

using UnityEngine;


public class GameManager : Singleton<GameManager>
{

    public int scoreCurrent = 0;
    bool isScoreDirty = false;
    UIManager uiManager;
    ShieldSpawner[] shieldSpawners = new ShieldSpawner[3];
    EnemySpawner[] eSpawners = new EnemySpawner[7];
    [SerializeField] int enemiesToKill;
    public float difficultySubtract = 0;
    
    void OnEnable()
    {
        uiManager = GetComponent<UIManager>();
        shieldSpawners = FindObjectsByType<ShieldSpawner>(FindObjectsSortMode.None);
        eSpawners = FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None);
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

    void initEnemy(Enemy e)
    {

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

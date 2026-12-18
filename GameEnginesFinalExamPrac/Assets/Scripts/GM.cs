using UnityEngine;
using UnityEngine.InputSystem.XR;
using Assets.GameData;
using System.ComponentModel;

public class GM : Singleton<GM>
{
    public int scoreCurrent = 0;
    bool isScoreDirty = false;
    UIManager uiManager;
    ShieldSpawner[] shieldSpawners = new ShieldSpawner[3];
    BreakableSpawner[] eSpawners = new BreakableSpawner[7];
    [SerializeField] int enemiesToKill;
    public float difficultySubtract = 0;
    [SerializeField] SIEnemies SIenemies;


    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}

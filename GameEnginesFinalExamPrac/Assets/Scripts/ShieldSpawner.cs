using Unity.VisualScripting;
using UnityEngine;

public class ShieldSpawner : BreakableSpawner
{
    [SerializeField] GameObject shieldObj;
    public override Breakable spawn()
    {
        Breakable shield = Instantiate(shieldObj.GetComponentInChildren<Breakable>(), this.transform.position, Quaternion.identity);
        return shield;
    }
}

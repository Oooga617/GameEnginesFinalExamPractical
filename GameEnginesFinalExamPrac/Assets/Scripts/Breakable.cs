using Unity.VisualScripting;
using UnityEngine;

public class Breakable : MonoBehaviour
{
    protected void OnCollisionEnter2D(Collision2D collision)
    {
        if (collision.gameObject.CompareTag("bullet"))
        {
            //whatever behavior should happen on getting hit with bullet
            OnDeath();
        }
    }

    protected virtual void OnDeath()
    {
        this.gameObject.SetActive(false);
    }
}

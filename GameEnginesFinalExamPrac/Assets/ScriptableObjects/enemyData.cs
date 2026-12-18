using UnityEngine;

[CreateAssetMenu(fileName = "PointsData", menuName = "Scriptable Objects/PointsData")]
public class EnemyData : ScriptableObject
{
    public int pointsOnKill;
    public float moveSpeed;
}

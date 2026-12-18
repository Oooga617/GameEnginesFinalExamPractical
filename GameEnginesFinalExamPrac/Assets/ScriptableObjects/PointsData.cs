using UnityEngine;

[CreateAssetMenu(fileName = "PointsData", menuName = "Scriptable Objects/PointsData")]
public class PointsData : ScriptableObject
{
    public int pointsGiven;
    public int moveSpeed;
    public int timeToFire;
}

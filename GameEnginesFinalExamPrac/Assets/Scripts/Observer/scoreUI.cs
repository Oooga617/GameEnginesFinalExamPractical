using UnityEngine;
using TMPro;
using Unity.VisualScripting;

public class scoreUI : Observer
{
    [SerializeField] TextMeshProUGUI scoreDisplay;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        scoreDisplay.text = "Score: 0000";
    }

    public override void Notify(Subject subject)
    {
        scoreDisplay.text = "Score: " + GameManager.Instance.scoreCurrent;
    }
}

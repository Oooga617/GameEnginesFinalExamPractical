using UnityEngine;

public class UIManager : Subject
{
    [SerializeField] scoreUI scoreText;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void OnEnable()
    {
        if (scoreText)
        {
            Attach(scoreText);
        }
    }
    void OnDisable()
    {
        if (scoreText)
        {
            Detach(scoreText);
        }
    }

    public void updateScore()
    {
        NotifyObservers();
    }
}

using System.Collections;
using UnityEngine;

public class PlayerRespawning : MonoBehaviour, IPlayerState
{
    PlayerController _playerController;
    [SerializeField] float respawnTime = 2f;

    public void Handle(PlayerController playerController)
    {
        if (!_playerController)
            _playerController = playerController;
        StartCoroutine(respawnDelay());
    }

    IEnumerator respawnDelay()
    {
  
        _playerController.transform.localScale = new Vector2(0, 0);
        yield return new WaitForSeconds(respawnTime);
        _playerController.transform.localScale = new Vector2(0.8151979f, 0.3711773f);
        _playerController.isDead = false;
        _playerController.goIdle();
        yield return null;
    }
}

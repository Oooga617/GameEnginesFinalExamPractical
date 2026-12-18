using UnityEngine;

public class PlayerIdle : MonoBehaviour, IPlayerState
{
    PlayerController _playerController;

    public void Handle(PlayerController playerController)
    {
        if (!_playerController)
            _playerController = playerController;
        _playerController.currentSpeed = 0;
    }
}

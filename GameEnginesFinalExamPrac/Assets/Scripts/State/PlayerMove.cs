using UnityEngine;

public class PlayerMove : MonoBehaviour, IPlayerState
{
    PlayerController _playerController;
    private float moveX;
    Vector2 dir;

    public void Handle(PlayerController playerController)
    {
        if (!_playerController)
            _playerController = playerController;
        _playerController.currentSpeed = _playerController.moveSpeedMax;
    }

    void Update()
    {
        if (_playerController)
        {
            if (_playerController.currentSpeed >0)
            {
                moveX = Input.GetAxis("Horizontal");
            }
        }
    }

    void FixedUpdate()
    {
        if (_playerController && _playerController.currentSpeed>0)
        {
            dir = new Vector2(moveX* _playerController.currentSpeed, 0);
            _playerController.rb.AddForce(dir);
        }
    }
}

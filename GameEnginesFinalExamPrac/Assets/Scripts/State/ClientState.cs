using UnityEngine;

public class ClientState : MonoBehaviour
{
    PlayerController _playerController;
    PlayerStateContext _pStateContext;
    float moveX;

    void Start()
    {
        _playerController = (PlayerController)FindObjectOfType(typeof(PlayerController));
        
    }

    void Update()
    {
        moveX = Input.GetAxis("Horizontal");
        if (moveX != 0 && !(_playerController._playerStateContext.CurrentState is PlayerMove))
        {
            Debug.Log("supposed to move");
            _playerController.goMove();
        }
        else if (Input.GetKeyDown(KeyCode.E) && !(_playerController._playerStateContext.CurrentState is PlayerShoot))
        {

            _playerController.goShoot();
        }
        else
        {

            _playerController.goIdle();
        }




    }
}

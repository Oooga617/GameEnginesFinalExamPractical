using System.Collections;
using UnityEngine;

public class PlayerShoot : MonoBehaviour, IPlayerState
{
    PlayerController _playerController;


    public void Handle(PlayerController playerController)
    {
        if (!_playerController)
            _playerController = playerController;
        StartCoroutine(shootBullet());
    }

    void OnDisable()
    {
        StopAllCoroutines();
    }

    IEnumerator shootBullet()
    {
        _playerController.ClientObjPool.Spawn();

        yield return new WaitForSeconds(_playerController.shootCoolDown);

        if(_playerController.hasShot == true)
            _playerController.hasShot = false;

        yield return null;
    }


        
}

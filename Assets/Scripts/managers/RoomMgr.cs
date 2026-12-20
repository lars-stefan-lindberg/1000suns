using UnityEngine;
using UnityEngine.Events;
using FunkyCode;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

//Standard room size: X: 40, Y: 22.5
public class RoomMgr : MonoBehaviour
{
    [SerializeField] private List<GameObject> roomObjectsToLoad;
    [SerializeField] private DarknessLevel _darknessLevelService;
    [SerializeField] private DarknessLevelType _darknessLevelType;
    [SerializeField] private bool _disableUnloadRoomObjects = false;  //Can be used when player exits room, but camera is still active in previous room, like Cave-56
    [SerializeField] private bool _isSecretRoom = false;
    public UnityEvent OnRoomEnter;
    public UnityEvent OnRoomExit;
    public UnityEvent CustomCameraHandling;
    private float _darknessFadeSpeed = 9f;
    private Coroutine _fadeDarknessCoroutine;
    private Coroutine _unloadRoomObjectsCoroutine;
    private float _roomTransitionDelay = 1.1f;  //Need to give time for room transition, but also retry room
    private float _darknessIncreaseDelay = 0.3f;
    private Color _darknessColor;

    void Start()
    {
        //_darknessColor = _darknessLevelService.GetColorForLevel(_darknessLevelType);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if(other.CompareTag("Player"))
        {
            if(_unloadRoomObjectsCoroutine != null) {
                StopCoroutine(_unloadRoomObjectsCoroutine);
            }
            if(roomObjectsToLoad != null) {
                foreach (GameObject roomObject in roomObjectsToLoad) {
                    roomObject.SetActive(true);
                }
            }
            // Color darknessColor = LightingManager2D.Get().profile.DarknessColor;
            // if(darknessColor != _darknessColor) {
            //     if(IsBrighterThan(_darknessColor, darknessColor)) {
            //         _fadeDarknessCoroutine = StartCoroutine(FadeDarkness(darknessColor, _darknessIncreaseDelay));
            //     } else {
            //         _fadeDarknessCoroutine = StartCoroutine(FadeDarkness(darknessColor, 0f));
            //     }
            // }
            OnRoomEnter?.Invoke();
            if(CustomCameraHandling.GetPersistentEventCount() > 0) {
                CustomCameraHandling.Invoke();
            } else {
                ActivateMainCameraIfNeeded();
            }

            if(_isSecretRoom) {
                AudioStateManager.obj.SetDucked(true);
            }
        }
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (other.CompareTag("Player"))
        {
            // if(_fadeDarknessCoroutine != null) {
            //     StopCoroutine(_fadeDarknessCoroutine);
            // }
            if(gameObject.activeSelf && !_disableUnloadRoomObjects) {
                _unloadRoomObjectsCoroutine = StartCoroutine(UnloadRoomObjects());
            }
            
            OnRoomExit?.Invoke();
        }
    }

    //Default camera handling, can also be used as fallback from custom camera handling
    public void ActivateMainCameraIfNeeded() {
        StartCoroutine(MaybeActivateMainCamera());
    }

    //Used if we hit play mode from within a room
    private IEnumerator MaybeActivateMainCamera() {
        yield return new WaitForSeconds(_roomTransitionDelay);
        if(!CameraManager.obj.IsRoomCameraActivated()) {
            ActivateMainCamera();
        }
    }

    public void ActivateMainCamera() {
        GameObject[] sceneGameObjects = gameObject.scene.GetRootGameObjects();
        GameObject mainCamera = sceneGameObjects.First(gameObject => gameObject.CompareTag("MainCamera"));
        RoomCameraController cameraController = mainCamera.GetComponent<RoomCameraController>();
        GameObject room = sceneGameObjects.First(gameObject => gameObject.CompareTag("Room"));
        Collider2D roomCollider = room.GetComponent<Collider2D>();
        CameraManager.obj.EnterRoom(cameraController, roomCollider, Player.obj.transform, transform.position);
    }

    private IEnumerator UnloadRoomObjects() {
        yield return new WaitForSeconds(_roomTransitionDelay);
        foreach (GameObject roomObject in roomObjectsToLoad) {
            roomObject.SetActive(false);
        }
    }

    // private IEnumerator FadeDarkness(Color startColor, float delay) {
    //     yield return new WaitForSeconds(delay); //If changing to brighter, it looks better if we wait for room transition to complete

    //     if (startColor == _darknessColor)
    //     {
    //         LightingManager2D.Get().profile.DarknessColor = _darknessColor;
    //         yield break;
    //     }

    //     float t = 0f;
    //     while (t < 1f)
    //     {
    //         t = Mathf.Clamp01(t + (_darknessFadeSpeed * Time.deltaTime));
    //         LightingManager2D.Get().profile.DarknessColor = Color.Lerp(startColor, _darknessColor, t);
    //         yield return null;
    //     }

    //     LightingManager2D.Get().profile.DarknessColor = _darknessColor;
    // }

    private static bool IsBrighterThan(Color a, Color b)
    {
        return GetLuminance(a) > GetLuminance(b);
    }

    private static float GetLuminance(Color c)
    {
        // Standard Rec. 709 luminance formula
        return 0.2126f * c.r +
            0.7152f * c.g +
            0.0722f * c.b;
    }
}

using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

public class Cave66RoomManager : MonoBehaviour
{
    [Serializable]
    private class StageGrounds {
        [Tooltip("Moveable grounds that move in when this boss stage starts, and move out and despawn when it ends.")]
        public MoveableGround[] grounds;
    }

    private const int FirstStageIndex = 0;
    // Used for "no stage" when only grounds of one stage should move, like before the first stage
    private const int NoStageIndex = -1;
    private const float DefaultGroundRumbleLingerDuration = 0.75f;
    private const float DefaultGroundChangeDelay = 1f;
    // The intro moves the first stage's grounds in right after the boss has entered, without a rumble lead-in
    private const float IntroGroundChangeDelay = 0f;
    private const float DefaultForcePushHitRadiusMultiplier = 2f;
    private const float MinForcePushHitRadiusMultiplier = 1f;

    [SerializeField] private GameEventId _bossFightStarted;
    [SerializeField] private GameEventId _bossDefeated;
    [SerializeField] private SpawnPoint _bossSpawnPoint;
    [Tooltip("Scene placed boss, positioned off screen to the left. Keep it disabled in the scene, it's enabled when the fight starts.")]
    [SerializeField] private CaveBossFight _boss;
    [Tooltip("Room camera (with RoomCameraController) used when the fight starts, and when respawning mid fight.")]
    [SerializeField] private GameObject _fightCamera;
    [Tooltip("Used for the default main camera handling when the fight isn't active.")]
    [SerializeField] private RoomMgr _roomMgr;
    [Tooltip("Hidden once the boss is defeated.")]
    [SerializeField] private GameObject[] _fightObjects;
    [Tooltip("Seconds before the first attack after the boss has entered.")]
    [SerializeField] private float _firstAttackDelay = 1f;
    [Tooltip("Seconds before the first attack when respawning mid fight.")]
    [SerializeField] private float _resumeDelay = 2f;
    [Tooltip("If false, the fight uses fixed ground: the stage grounds below stay despawned, and the boss continues right after its hit reaction " +
             "(no ground change delay or rumble). The assignments are kept, so the moveable ground variant can be switched back on.")]
    [SerializeField] private bool _useMoveableGrounds = true;
    [Tooltip("Moveable grounds per boss stage (element index = stage, which is the number of hits the boss has taken). " +
             "Inactive at room start, moved from start to end position when the stage starts, and back to start position and despawned when it ends. " +
             "A ground assigned to consecutive stages stays up until the last of them ends.")]
    [SerializeField] private StageGrounds[] _stageGrounds;
    [Tooltip("Seconds between the boss getting hit (the rumble starts right away) and the grounds starting to move for the next stage. " +
             "The boss waits until the grounds have arrived before attacking again.")]
    [SerializeField, Min(0f)] private float _groundChangeDelay = DefaultGroundChangeDelay;
    [Tooltip("Seconds the boss rumble keeps going after the moveable grounds have arrived. The fight continues right away.")]
    [SerializeField, Min(0f)] private float _groundRumbleLingerDuration = DefaultGroundRumbleLingerDuration;
    [Tooltip("Multiplies Eli's force push projectile hit radius while the fight is active, so the orbs are easier to hit. 1 = normal size.")]
    [SerializeField, Min(MinForcePushHitRadiusMultiplier)] private float _forcePushHitRadiusMultiplier = DefaultForcePushHitRadiusMultiplier;
    [Tooltip("Elevators that start moving up when the fight starts (and when it starts over after a death).")]
    [SerializeField] private FloatingPlatformElevator[] _elevatorsStartingUp;
    [Tooltip("Elevators that start moving down when the fight starts (and when it starts over after a death).")]
    [SerializeField] private FloatingPlatformElevator[] _elevatorsStartingDown;

    private bool _isStarted;
    private bool _isForcePushHitRadiusIncreased;
    private Coroutine _stopGroundRumbleRoutine;

    void Start() {
        DespawnAllStageGrounds();

        // Also loaded as an adjacent room, only handle the boss when (re)spawning in this room
        if(gameObject.scene != SceneManager.GetActiveScene())
            return;

        // The boss is disabled until the fight starts, so make sure the orbs can't be grabbed before that
        CaveBossOrb.SetGrabbingEnabled(false);

        if(GameManager.obj.HasEvent(_bossDefeated)) {
            _boss.gameObject.SetActive(false);
            HideFightObjects();
        } else if(GameManager.obj.HasEvent(_bossFightStarted)) {
            _isStarted = true;
            _boss.gameObject.SetActive(true);
            _boss.Defeated += EndFight;
            _boss.StageCleared += OnBossStageCleared;
            _boss.PlaceAtFightPosition();
            // Dying resets the fight to the first stage, which starts right away, so its grounds are already in place
            foreach(var ground in GetStageGrounds(FirstStageIndex))
                ground.Spawn(MoveableGround.Position.End);
            IncreaseForcePushHitRadius();
            StartElevators();
            _boss.StartFighting(_resumeDelay);
        }
    }

    // Called from a trigger when the player enters the room the first time
    public void StartFight() {
        if(_isStarted || GameManager.obj.HasEvent(_bossDefeated))
            return;
        _isStarted = true;
        StartCoroutine(Intro());
    }

    private IEnumerator Intro() {
        var activePlayerType = PlayerManager.obj.GetActivePlayerType();
        PlayerManager.obj.FreezePlayer(activePlayerType);
        ActivateFightCamera();
        _boss.gameObject.SetActive(true);
        _boss.Defeated += EndFight;
        _boss.StageCleared += OnBossStageCleared;
        yield return _boss.Enter();
        // The first stage's grounds move in after the boss has entered, and are in place before it attacks
        yield return ChangeStageGrounds(NoStageIndex, FirstStageIndex, IntroGroundChangeDelay);
        PlayerManager.obj.UnfreezePlayer(activePlayerType);
        IncreaseForcePushHitRadius();
        StartElevators();
        _boss.StartFighting(_firstAttackDelay);

        GameManager.obj.SetCurrentSpawnPointId(_bossSpawnPoint.SpawnPointID);
        GameManager.obj.RegisterEvent(_bossFightStarted);
        SaveManager.obj.SaveGame(SceneManager.GetActiveScene().name);
    }

    // Hooked up to RoomMgr's Custom Camera Handling event (fired when the player enters/respawns in the room).
    // Uses the fight camera while the fight is active, otherwise RoomMgr's default main camera handling.
    public void HandleCamera() {
        bool isFightActive = GameManager.obj.HasEvent(_bossFightStarted) && !GameManager.obj.HasEvent(_bossDefeated);
        if(isFightActive)
            ActivateFightCamera();
        else
            _roomMgr.ActivateMainCameraIfNeeded();
    }

    private void ActivateFightCamera() {
        Transform player = PlayerManager.obj.GetPlayerTransform(PlayerManager.obj.GetActivePlayerType());
        GameObject room = gameObject.scene.GetRootGameObjects().First(rootObject => rootObject.CompareTag("Room"));
        CameraManager.obj.EnterRoom(_fightCamera.GetComponent<RoomCameraController>(), room.GetComponent<Collider2D>(), player, player.position);
    }

    // The boss despawns itself after the retreat
    private void EndFight() {
        RestoreForcePushHitRadius();
        HideFightObjects();
        StopElevators();
        GameManager.obj.RegisterEvent(_bossDefeated);
        SaveManager.obj.SaveGame(SceneManager.GetActiveScene().name);
    }

    // Called right when the boss gets hit. Holds the boss after its hit reaction until the ground change delay has passed,
    // the cleared stage's grounds have moved out and the next stage's grounds have moved in
    private void OnBossStageCleared(int clearedStageIndex) {
        _boss.HoldStageStart();
        StartCoroutine(ChangeStageGroundsThenReleaseBoss(clearedStageIndex, clearedStageIndex + 1));
    }

    private IEnumerator ChangeStageGroundsThenReleaseBoss(int outgoingStageIndex, int incomingStageIndex) {
        yield return ChangeStageGrounds(outgoingStageIndex, incomingStageIndex, _groundChangeDelay);
        // The boss destroys itself after the final retreat
        if(_boss != null)
            _boss.ReleaseStageStart();
    }

    // Starts the rumble, waits delayBeforeMoving seconds, then moves the outgoing stage's grounds to their start position and
    // despawns them, and spawns the incoming stage's grounds at their start position and moves them to their end position.
    // Completes when all grounds have arrived; the rumble then lingers for the ground rumble linger duration.
    // Grounds assigned to both stages stay where they are, so a ground can be kept up over several stages.
    private IEnumerator ChangeStageGrounds(int outgoingStageIndex, int incomingStageIndex, float delayBeforeMoving) {
        MoveableGround[] outgoingStageGrounds = GetStageGrounds(outgoingStageIndex);
        MoveableGround[] incomingStageGrounds = GetStageGrounds(incomingStageIndex);
        MoveableGround[] outgoingGrounds = outgoingStageGrounds.Except(incomingStageGrounds).ToArray();
        MoveableGround[] incomingGrounds = incomingStageGrounds.Except(outgoingStageGrounds).ToArray();
        if(outgoingGrounds.Length == 0 && incomingGrounds.Length == 0)
            yield break;

        // A lingering rumble from a previous ground change continues into this one
        if(_stopGroundRumbleRoutine != null) {
            StopCoroutine(_stopGroundRumbleRoutine);
            _stopGroundRumbleRoutine = null;
        }
        _boss.StartContinuousRumble();
        if(delayBeforeMoving > 0f)
            yield return new WaitForSeconds(delayBeforeMoving);

        foreach(var ground in outgoingGrounds)
            ground.MoveToStart();
        foreach(var ground in incomingGrounds) {
            ground.Spawn(MoveableGround.Position.Start);
            ground.MoveToEnd();
        }

        foreach(var ground in outgoingGrounds.Concat(incomingGrounds))
            while(ground.IsMoving)
                yield return null;

        foreach(var ground in outgoingGrounds)
            ground.Despawn();
        // Runs on its own, so the fight doesn't wait for the rumble to end
        _stopGroundRumbleRoutine = StartCoroutine(StopGroundRumbleAfterLinger());
    }

    private IEnumerator StopGroundRumbleAfterLinger() {
        yield return new WaitForSeconds(_groundRumbleLingerDuration);
        _stopGroundRumbleRoutine = null;
        // The boss destroys itself after the final retreat
        if(_boss != null)
            _boss.StopContinuousRumble();
    }

    private void DespawnAllStageGrounds() {
        if(_stageGrounds == null)
            return;
        foreach(var stage in _stageGrounds)
            foreach(var ground in stage.grounds)
                if(ground != null)
                    ground.Despawn();
    }

    // Empty for stages without grounds, so stages can be left unassigned. Always empty when moveable grounds are turned off
    private MoveableGround[] GetStageGrounds(int stageIndex) {
        if(!_useMoveableGrounds || _stageGrounds == null || stageIndex < 0 || stageIndex >= _stageGrounds.Length || _stageGrounds[stageIndex].grounds == null)
            return Array.Empty<MoveableGround>();
        return _stageGrounds[stageIndex].grounds.Where(ground => ground != null).ToArray();
    }

    // ProjectileManager is persistent, so the bigger hit radius must not outlive this room (death reloads, leaving the room)
    void OnDestroy() {
        RestoreForcePushHitRadius();
    }

    private void IncreaseForcePushHitRadius() {
        if(ProjectileManager.obj == null)
            return;
        ProjectileManager.obj.SetHitRadiusMultiplier(_forcePushHitRadiusMultiplier);
        _isForcePushHitRadiusIncreased = true;
    }

    // Only restores what this room changed, so an adjacent-room instance never resets another room's setting
    private void RestoreForcePushHitRadius() {
        if(!_isForcePushHitRadiusIncreased)
            return;
        _isForcePushHitRadiusIncreased = false;
        if(ProjectileManager.obj != null)
            ProjectileManager.obj.ResetHitRadiusMultiplier();
    }

    // Puts every elevator back at its initial point, then starts it in its fight direction.
    // A death reloads the room, so this also runs when the fight starts over
    private void StartElevators() {
        if(_elevatorsStartingUp != null) {
            foreach(var elevator in _elevatorsStartingUp) {
                if(elevator == null)
                    continue;
                elevator.ResetElevator();
                elevator.StartMovingUp();
            }
        }
        if(_elevatorsStartingDown != null) {
            foreach(var elevator in _elevatorsStartingDown) {
                if(elevator == null)
                    continue;
                elevator.ResetElevator();
                elevator.StartMovingDown();
            }
        }
    }

    // Lets every elevator slow down to a stop wherever it is (an elevator waiting at a point stays there)
    private void StopElevators() {
        foreach(var elevator in GetAllElevators())
            elevator.StopMoving();
    }

    private FloatingPlatformElevator[] GetAllElevators() {
        var elevatorsStartingUp = _elevatorsStartingUp ?? Array.Empty<FloatingPlatformElevator>();
        var elevatorsStartingDown = _elevatorsStartingDown ?? Array.Empty<FloatingPlatformElevator>();
        return elevatorsStartingUp.Concat(elevatorsStartingDown).Where(elevator => elevator != null).ToArray();
    }

    private void HideFightObjects() {
        foreach(var fightObject in _fightObjects)
            fightObject.SetActive(false);
    }
}

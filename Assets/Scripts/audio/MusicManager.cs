using UnityEngine;
using FMOD.Studio;
using FMODUnity;
using System.Collections;

public class MusicManager : MonoBehaviour
{
    public static MusicManager obj;
    [SerializeField] private MusicLibrary musicLibrary;
    [SerializeField] private MusicTrack _caveMain;

    private EventInstance currentInstance;
    private MusicTrack currentTrack;
    private PARAMETER_ID endingParamId;
    private bool currentTrackHasEnding;
    private enum MusicLogicalState {
        None,
        Playing
    }
    private MusicLogicalState _musicLogicalState = MusicLogicalState.None;
    private const float NormalPitch = 1f;
    private float _pitch = NormalPitch;

    void Awake()
    {
        obj = this;
    }

    // Public API — this is what scenes call
    public void Play(MusicTrack track, MusicParameter[] parameters = null)
    {
        if (track == null)
            return;

        if (currentTrack == track)
            return; // already playing

        _musicLogicalState = MusicLogicalState.Playing;
        currentTrack = track;

        SwapTrack(track, parameters);
    }

    public void Stop()
    {
        if(currentTrack == null)
            return;
        if(_musicLogicalState == MusicLogicalState.None)
            return;

        _musicLogicalState = MusicLogicalState.None;
        currentTrack = null;

        StartCoroutine(StopCurrent());
    }

    public void StopImmediate()
    {
        if(currentTrack == null)
            return;
        if(_musicLogicalState == MusicLogicalState.None)
            return;

        _musicLogicalState = MusicLogicalState.None;
        currentTrack = null;

        StartCoroutine(StopCurrentImmediately());
    }

    public void Pause()
    {
        if (!currentInstance.isValid())
            return;

        currentInstance.setPaused(true);
    }

    public void Resume()
    {
        if (!currentInstance.isValid())
            return;

        currentInstance.setPaused(false);
    }

    public void EndCurrentTrack()
    {
        if (_musicLogicalState != MusicLogicalState.Playing)
            return;

        if (!currentTrackHasEnding)
            return;

        currentInstance.setParameterByID(endingParamId, 1f, true);

        // Release ownership immediately (FMOD will finish playback)
        currentInstance.release();
        currentInstance.clearHandle();

        // Logically, music is now done
        currentTrack = null;
        _musicLogicalState = MusicLogicalState.None;
    }

    public void EndCurrentTrackKeepInstance()
    {
        if (_musicLogicalState != MusicLogicalState.Playing)
            return;

        if (!currentTrackHasEnding)
            return;

        currentInstance.setParameterByID(endingParamId, 1f, true);
    }

    public MusicTrack CurrentTrack => currentTrack;
    public EventInstance CurrentInstance => currentInstance;

    /// <summary>
    /// Sets the music's pitch multiplier (1 = normal). Lower values slow the music down and lower its pitch, like a tape
    /// slowing down. Also applied to tracks started later, until set back to 1.
    /// </summary>
    public void SetPitch(float pitch)
    {
        _pitch = pitch;
        if (currentInstance.isValid())
            currentInstance.setPitch(pitch);
    }

    public bool IsPlaying()
    {
        return _musicLogicalState == MusicLogicalState.Playing;
    }

    public void PlayById(string trackId)
    {
        if (musicLibrary == null)
            return;

        musicLibrary.Init();
        var track = musicLibrary.GetById(trackId);
        Play(track);
    }

    private void SwapTrack(MusicTrack nextTrack, MusicParameter[] parameters = null)
    {
        // Fade out old (FMOD handles timing)
        if (currentInstance.isValid())
        {
            currentInstance.stop(FMOD.Studio.STOP_MODE.ALLOWFADEOUT);
            currentInstance.release();
            currentInstance.clearHandle();
        }

        // Start new
        currentInstance = RuntimeManager.CreateInstance(nextTrack.eventRef);
        currentInstance.setPitch(_pitch);
        currentTrackHasEnding = nextTrack.hasEnding;
        if(currentTrackHasEnding) {
            currentInstance.getDescription(out var desc);
            desc.getParameterDescriptionByName(
                nextTrack.endingParameterName,
                out var paramDesc
            );
            endingParamId = paramDesc.id;

            // Ensure we're in "normal" mode
            currentInstance.setParameterByID(endingParamId, 0f);
        }

        // Apply custom parameters before starting
        if (parameters != null)
        {
            foreach (var param in parameters)
            {
                currentInstance.setParameterByName(param.parameterName, param.value);
            }
        }

        currentInstance.start();
    }

    IEnumerator StopCurrent()
    {
        if (!currentInstance.isValid())
            yield break;

        currentInstance.stop(FMOD.Studio.STOP_MODE.ALLOWFADEOUT);
        currentInstance.release();
        currentInstance.clearHandle();
    }

    IEnumerator StopCurrentImmediately()
    {
        if (!currentInstance.isValid())
            yield break;

        currentInstance.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
        currentInstance.release();
        currentInstance.clearHandle();
    }

    void OnDestroy()
    {
        if (currentInstance.isValid())
        {
            currentInstance.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
            currentInstance.release();
        }
        obj = null;
    }

    //For debugging
    [ContextMenu("Play cave main")]
    public void PlayCaveMain() {
        var parameter = new MusicParameter();
        parameter.parameterName = "caveMainIntro";
        parameter.value = 1;
        Play(_caveMain, new MusicParameter[] { parameter });
    }
}

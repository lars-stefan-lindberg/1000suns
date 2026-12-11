using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

public class GhostTrailManager : MonoBehaviour
{
    [SerializeField] private SpriteRenderer _renderer;
    [SerializeField] private Transform _mainTransform;
    [SerializeField] private Color[] _trailColors;
    [SerializeField] private Color _fadeColor;
    [SerializeField] private float _fadeTime;
    [SerializeField] private float _ghostInterval;
    private Transform _transform;
    private Sequence _ghostSequence;
    // Renderer.material creates per-ghost instances that Unity doesn't destroy with the renderer
    private readonly List<Material> _ghostMaterialInstances = new List<Material>();

    /// <summary>
    /// How long one ShowGhosts call takes, from the first ghost being placed until the last ghost has faded out.
    /// </summary>
    public float TotalDuration => (_transform != null ? _transform.childCount : transform.childCount) * _ghostInterval + _fadeTime;

    void Awake() {
        _transform = transform;
    }

    public void ShowGhosts() {
        Sequence s = DOTween.Sequence();
        _ghostSequence = s;

        for (int i = 0; i < _transform.childCount; i++)
        {
            Transform currentGhost = _transform.GetChild(i);
            SpriteRenderer ghostRenderer = currentGhost.GetComponent<SpriteRenderer>();
            Material ghostMaterial = ghostRenderer.material;
            if (!_ghostMaterialInstances.Contains(ghostMaterial))
                _ghostMaterialInstances.Add(ghostMaterial);

            s.AppendCallback(()=> currentGhost.position = _mainTransform.position);
            s.AppendCallback(() => ghostRenderer.flipX = _renderer.flipX);
            s.AppendCallback(()=> ghostRenderer.sprite = _renderer.sprite);
            s.Append(ghostMaterial.DOColor(_trailColors[i], 0));
            s.AppendCallback(() => FadeGhost(ghostRenderer));
            s.AppendInterval(_ghostInterval);
        }
    }

    /// <summary>
    /// Stops placing the remaining ghosts of the current ShowGhosts call. Ghosts that are already placed keep fading out.
    /// </summary>
    public void StopPlacingGhosts() {
        _ghostSequence?.Kill();
        _ghostSequence = null;
    }

    private void FadeGhost(SpriteRenderer ghostRenderer) {
        ghostRenderer.material.DOKill();
        ghostRenderer.material.DOColor(_fadeColor, _fadeTime);
    }

    private void OnDestroy() {
        _ghostSequence?.Kill();
        foreach (Material ghostMaterial in _ghostMaterialInstances)
        {
            if (ghostMaterial == null)
                continue;
            ghostMaterial.DOKill();
            Destroy(ghostMaterial);
        }
        _ghostMaterialInstances.Clear();
    }
}

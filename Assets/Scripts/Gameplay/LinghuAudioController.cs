using System.Collections.Generic;
using Linghu.Art;
using UnityEngine;

namespace Linghu.Gameplay
{
    /// <summary>
    /// Layered audio bus controller (Music + MusicDuck, SFX pool with pitch variation & cooldown dedup, UI)
    /// using squared perceptual volume curves (0..1 slider -> gain^2) over the 21 bundled WAV clips.
    /// </summary>
    public sealed class LinghuAudioController : MonoBehaviour
    {
        public LinghuArtRegistry artRegistry;

        [Range(0f, 1f)] public float masterVolume = 1.0f;
        [Range(0f, 1f)] public float musicVolume = 0.60f;
        [Range(0f, 1f)] public float sfxVolume = 0.85f;
        [Range(0f, 1f)] public float uiVolume = 0.85f;

        private AudioSource _bgmSource;
        private AudioClip _pendingBgm;
        private AudioSource _uiSource;
        private AudioSource[] _sfxPool;
        private int _sfxCursor;

        private bool _muted;
        private string _currentBgmKey = "";
        private float _duckGain = 1.0f;
        private float _duckTimer;
        private float _duckTarget = 1.0f;
        private readonly Dictionary<string, float> _lastPlayedTime = new Dictionary<string, float>();

        public bool IsMuted => _muted;

        private void Awake()
        {
            _bgmSource = gameObject.AddComponent<AudioSource>();
            _bgmSource.loop = true;
            _bgmSource.playOnAwake = false;

            _uiSource = gameObject.AddComponent<AudioSource>();
            _uiSource.loop = false;
            _uiSource.playOnAwake = false;

            _sfxPool = new AudioSource[4];
            for (int i = 0; i < _sfxPool.Length; i++)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.loop = false;
                src.playOnAwake = false;
                _sfxPool[i] = src;
            }
            ApplyBusVolumes();
        }

        private void Update()
        {
            if (_pendingBgm != null) TryStartBgm();
            if (_duckTimer > 0f)
            {
                _duckTimer -= Time.unscaledDeltaTime;
                if (_duckTimer <= 0f) _duckTarget = 1.0f;
            }
            float next = Mathf.MoveTowards(_duckGain, _duckTarget, Time.unscaledDeltaTime * 3.5f);
            if (!Mathf.Approximately(next, _duckGain))
            {
                _duckGain = next;
                ApplyBusVolumes();
            }
        }

        public void SetBusVolumes(float master, float music, float sfx, float ui)
        {
            masterVolume = Mathf.Clamp01(master);
            musicVolume = Mathf.Clamp01(music);
            sfxVolume = Mathf.Clamp01(sfx);
            uiVolume = Mathf.Clamp01(ui);
            ApplyBusVolumes();
        }

        private void ApplyBusVolumes()
        {
            float mGain = _muted ? 0f : (masterVolume * masterVolume);
            if (_bgmSource != null)
            {
                _bgmSource.mute = _muted || musicVolume <= 0f;
                _bgmSource.volume = mGain * (musicVolume * musicVolume) * _duckGain;
            }
            if (_uiSource != null)
            {
                _uiSource.mute = _muted || uiVolume <= 0f;
                _uiSource.volume = mGain * (uiVolume * uiVolume);
            }
            if (_sfxPool != null)
            {
                float sGain = mGain * (sfxVolume * sfxVolume);
                for (int i = 0; i < _sfxPool.Length; i++)
                {
                    if (_sfxPool[i] == null) continue;
                    _sfxPool[i].mute = _muted || sfxVolume <= 0f;
                    _sfxPool[i].volume = sGain;
                }
            }
        }

        public void ToggleMute()
        {
            _muted = !_muted;
            ApplyBusVolumes();
        }

        public void DuckBgm(float durationSec = 1.2f, float targetFactor = 0.35f)
        {
            _duckTarget = Mathf.Clamp(targetFactor, 0.1f, 1.0f);
            _duckTimer = Mathf.Max(_duckTimer, durationSec);
        }

        public void PlayLobbyBgm() => PlayBgm("audio/original-v1/music-lobby.wav");
        public void PlayBattleBgm() => PlayBgm("audio/original-v1/music-battle.wav");

        private void PlayBgm(string key)
        {
            if (artRegistry == null || _bgmSource == null || _currentBgmKey == key) return;
            var clip = artRegistry.GetAudio(key);
            if (clip == null) return;
            // WebGL decodes audio asynchronously. Only the newest scene may start music.
            _currentBgmKey = key;
            _pendingBgm = clip;
            if (clip.loadState == AudioDataLoadState.Unloaded && !clip.LoadAudioData())
            {
                _pendingBgm = null;
                _currentBgmKey = "";
                return;
            }
            TryStartBgm();
        }

        private void TryStartBgm()
        {
            var state = _pendingBgm.loadState;
            if (state == AudioDataLoadState.Failed)
            {
                _pendingBgm = null;
                _currentBgmKey = "";
                return;
            }
            if (state != AudioDataLoadState.Loaded) return;
            _bgmSource.clip = _pendingBgm;
            _pendingBgm = null;
            ApplyBusVolumes();
            _bgmSource.Play();
        }

        public void PlayUiClick()
        {
            if (_muted || artRegistry == null || _uiSource == null) return;
            var clip = artRegistry.GetAudio("audio/original-v1/ui-click.wav");
            if (clip != null) _uiSource.PlayOneShot(clip);
        }

        public void PlaySfx(string shortName, float pitchJitter = 0.05f, float minCooldownSec = 0.045f)
        {
            if (_muted || artRegistry == null || _sfxPool == null || string.IsNullOrEmpty(shortName)) return;
            float now = Time.unscaledTime;
            if (minCooldownSec > 0f && _lastPlayedTime.TryGetValue(shortName, out float last) && now - last < minCooldownSec)
            {
                return;
            }
            var clip = artRegistry.GetAudio($"audio/original-v1/{shortName}.wav");
            if (clip == null) return;
            _lastPlayedTime[shortName] = now;

            var src = _sfxPool[_sfxCursor];
            _sfxCursor = (_sfxCursor + 1) % _sfxPool.Length;
            src.pitch = pitchJitter > 0f ? Random.Range(1f - pitchJitter, 1f + pitchJitter) : 1f;
            src.PlayOneShot(clip);
        }
    }
}

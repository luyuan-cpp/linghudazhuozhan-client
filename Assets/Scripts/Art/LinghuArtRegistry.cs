using System;
using System.Collections.Generic;
using UnityEngine;

namespace Linghu.Art
{
    [Serializable]
    public struct NamedSpriteEntry
    {
        public string key;
        public Sprite sprite;
    }

    [Serializable]
    public struct NamedAudioEntry
    {
        public string key;
        public AudioClip clip;
    }

    /// <summary>
    /// Auto-generated registry mapping relative art paths (from art/runtime/) to imported Unity Sprites & AudioClips.
    /// </summary>
    public sealed class LinghuArtRegistry : ScriptableObject
    {
        public NamedSpriteEntry[] sprites = Array.Empty<NamedSpriteEntry>();
        public NamedAudioEntry[] audioClips = Array.Empty<NamedAudioEntry>();

        private Dictionary<string, Sprite> _spriteLookup;
        private Dictionary<string, AudioClip> _audioLookup;

        private readonly Dictionary<string, Sprite> _downloaded = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

        public void Mount(Dictionary<string, Sprite> sprites)
        {
            foreach (var pair in sprites) _downloaded.Add(pair.Key, pair.Value);
        }

        public void ReleasePacks()
        {
            foreach (var sprite in _downloaded.Values)
            {
                Destroy(sprite.texture);
                Destroy(sprite);
            }
            _downloaded.Clear();
        }

        public Sprite GetSprite(string relativePath)
        {
            if (string.IsNullOrEmpty(relativePath)) return null;
            if (_downloaded.TryGetValue(relativePath, out var downloaded)) return downloaded;
            if (_spriteLookup == null)
            {
                _spriteLookup = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
                foreach (var e in sprites)
                {
                    if (!string.IsNullOrEmpty(e.key) && e.sprite != null)
                        _spriteLookup[e.key] = e.sprite;
                }
            }
            return _spriteLookup.TryGetValue(relativePath, out var sp) ? sp : null;
        }

        public AudioClip GetAudio(string relativePath)
        {
            if (string.IsNullOrEmpty(relativePath)) return null;
            if (_audioLookup == null)
            {
                _audioLookup = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
                foreach (var e in audioClips)
                {
                    if (!string.IsNullOrEmpty(e.key) && e.clip != null)
                        _audioLookup[e.key] = e.clip;
                }
            }
            return _audioLookup.TryGetValue(relativePath, out var clip) ? clip : null;
        }
    }
}

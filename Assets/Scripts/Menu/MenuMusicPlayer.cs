using System.Collections.Generic;
using UnityEngine;
using FactionCommand.Core;

namespace FactionCommand.Menu
{
    /// <summary>
    /// Original orchestral soundtrack player. Streams every clip in <c>Resources/Music/</c> as a playlist:
    /// always opens with the main theme, then plays the rest in shuffled rounds (every track once per
    /// round, never the same track twice in a row) with a short breath of silence between tracks.
    /// Volume follows <see cref="GameSettings.MusicVolume"/> live (Master is applied globally through
    /// <c>AudioListener.volume</c> by <see cref="GameSettings.Apply"/>). Fades in on start and ducks
    /// while the Tabletop Staging HUD is active. Uses unscaled time so the pause overlay never stalls it.
    /// </summary>
    public class MenuMusicPlayer : MonoBehaviour
    {
        public const string MusicFolder = "Music";
        public const string OpeningTrack = "MainMenuTheme";

        [Tooltip("Seconds to fade in from silence when the menu first opens.")]
        public float FadeInSeconds = 4f;

        [Tooltip("Seconds of silence between tracks.")]
        public float GapSeconds = 2.5f;

        [Tooltip("Music level (0..1, relative to the Music Volume setting) while in Tabletop Staging.")]
        public float StagingDuck = 0.35f;

        [Tooltip("How fast the level moves toward its target when ducking or un-ducking, in level units per second.")]
        public float DuckSpeed = 0.6f;

        private readonly List<AudioClip> _tracks = new List<AudioClip>();
        private readonly Queue<AudioClip> _queue = new Queue<AudioClip>();
        private AudioSource _source;
        private AudioClip _current;
        private float _fade;
        private float _duck = 1f;
        private float _duckTarget = 1f;
        private float _gapTimer = -1f;

        /// <summary>Title of the track currently playing (asset name), or null.</summary>
        public string CurrentTrackName => _current != null ? _current.name : null;

        private void Awake()
        {
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = false;
            _source.spatialBlend = 0f;
            _source.priority = 0;
            _source.ignoreListenerPause = true;
            _source.volume = 0f;

            _tracks.AddRange(Resources.LoadAll<AudioClip>(MusicFolder));
            _tracks.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            if (_tracks.Count == 0)
                Debug.LogWarning($"[MenuMusicPlayer] No music clips found in Resources/{MusicFolder}/.");
        }

        private void Start()
        {
            AudioClip opener = _tracks.Find(c => c.name == OpeningTrack);
            PlayClip(opener != null ? opener : NextTrack());
        }

        /// <summary>Called by <see cref="MainMenuController"/> on every screen change.</summary>
        public void OnScreenChanged(MenuScreen screen)
        {
            _duckTarget = screen == MenuScreen.TabletopStaging ? Mathf.Clamp01(StagingDuck) : 1f;
        }

        /// <summary>Skips straight to the next track in the shuffle.</summary>
        public void Skip()
        {
            _gapTimer = -1f;
            PlayClip(NextTrack());
        }

        private void PlayClip(AudioClip clip)
        {
            if (clip == null || _source == null) return;
            _current = clip;
            _source.clip = clip;
            _source.Play();
        }

        private AudioClip NextTrack()
        {
            if (_tracks.Count == 0) return null;
            if (_queue.Count == 0) RefillQueue();
            return _queue.Dequeue();
        }

        private void RefillQueue()
        {
            var round = new List<AudioClip>(_tracks);
            for (int i = round.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (round[i], round[j]) = (round[j], round[i]);
            }
            // Never repeat the track that just finished at the start of a new round.
            if (round.Count > 1 && round[0] == _current)
                (round[0], round[round.Count - 1]) = (round[round.Count - 1], round[0]);
            foreach (AudioClip c in round) _queue.Enqueue(c);
        }

        private void Update()
        {
            if (_source == null) return;
            float dt = Time.unscaledDeltaTime;
            _fade = FadeInSeconds <= 0f ? 1f : Mathf.MoveTowards(_fade, 1f, dt / FadeInSeconds);
            _duck = Mathf.MoveTowards(_duck, _duckTarget, dt * DuckSpeed);
            // Squared fade curve sounds more even to the ear than a linear ramp.
            _source.volume = Mathf.Clamp01(GameSettings.MusicVolume) * _fade * _fade * _duck;

            // Advance the playlist when a track ends (focus loss also stops playback, so only act while focused).
            if (_current != null && !_source.isPlaying && Application.isFocused)
            {
                if (_gapTimer < 0f) _gapTimer = GapSeconds;
                _gapTimer -= dt;
                if (_gapTimer <= 0f)
                {
                    _gapTimer = -1f;
                    PlayClip(NextTrack());
                }
            }
        }
    }
}

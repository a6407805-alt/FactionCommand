using UnityEngine;
using FactionCommand.Core;

namespace FactionCommand.Menu
{
    /// <summary>
    /// Streams and loops the original main menu theme (<c>Resources/MainMenuTheme.ogg</c>).
    /// Volume follows <see cref="GameSettings.MusicVolume"/> live (Master is applied globally through
    /// <c>AudioListener.volume</c> by <see cref="GameSettings.Apply"/>). Fades in on start and ducks
    /// while the Tabletop Staging HUD is active. Uses unscaled time so the pause overlay never stalls it.
    /// </summary>
    public class MenuMusicPlayer : MonoBehaviour
    {
        public const string ClipResourcePath = "MainMenuTheme";

        [Tooltip("Seconds to fade in from silence when the menu first opens.")]
        public float FadeInSeconds = 4f;

        [Tooltip("Music level (0..1, relative to the Music Volume setting) while in Tabletop Staging.")]
        public float StagingDuck = 0.35f;

        [Tooltip("How fast the level moves toward its target when ducking or un-ducking, in level units per second.")]
        public float DuckSpeed = 0.6f;

        private AudioSource _source;
        private float _fade;
        private float _duck = 1f;
        private float _duckTarget = 1f;

        private void Awake()
        {
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = true;
            _source.spatialBlend = 0f;
            _source.priority = 0;
            _source.ignoreListenerPause = true;
            _source.volume = 0f;
            _source.clip = Resources.Load<AudioClip>(ClipResourcePath);
            if (_source.clip == null)
                Debug.LogWarning($"[MenuMusicPlayer] Missing music clip at Resources/{ClipResourcePath}.");
        }

        private void Start()
        {
            if (_source.clip != null) _source.Play();
        }

        /// <summary>Called by <see cref="MainMenuController"/> on every screen change.</summary>
        public void OnScreenChanged(MenuScreen screen)
        {
            _duckTarget = screen == MenuScreen.TabletopStaging ? Mathf.Clamp01(StagingDuck) : 1f;
        }

        private void Update()
        {
            if (_source == null) return;
            float dt = Time.unscaledDeltaTime;
            _fade = FadeInSeconds <= 0f ? 1f : Mathf.MoveTowards(_fade, 1f, dt / FadeInSeconds);
            _duck = Mathf.MoveTowards(_duck, _duckTarget, dt * DuckSpeed);
            // Squared fade curve sounds more even to the ear than a linear ramp.
            _source.volume = Mathf.Clamp01(GameSettings.MusicVolume) * _fade * _fade * _duck;
        }
    }
}

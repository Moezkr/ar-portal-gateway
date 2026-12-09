using System.Collections;
using UnityEngine;

namespace ARPortal
{
    /// <summary>
    /// Nature soundscapes for every world + menu music + UI / portal sound effects.
    /// Outside the portal the ambience is a 3D source sitting in the doorway (you hear the forest "through the door");
    /// once you step inside it crossfades to a full stereo surround bed.
    /// </summary>
    public class AmbientAudioManager : MonoBehaviour
    {
        public static AmbientAudioManager Instance { get; private set; }

        private const string PrefKey = "arportal_sound_on";

        private AudioSource musicSource;
        private AudioSource insideSource;
        private AudioSource doorSource;
        private AudioSource sfxSource;
        private Transform listenerRig;

        private AudioClip clickClip, crossClip, openClip, menuClip;
        private string currentAmbienceId;
        private bool inWorld;
        private bool playerInside;
        private Transform doorAnchor;

        private float musicTarget, insideTarget, doorTarget;

        public bool SoundOn { get; private set; } = true;

        public static AmbientAudioManager Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("Ambient Audio Manager");
            DontDestroyOnLoad(go);
            return go.AddComponent<AmbientAudioManager>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            SoundOn = PlayerPrefs.GetInt(PrefKey, 1) == 1;

            // One listener that follows whichever camera is active (AR, gyro fallback or menu).
            foreach (var l in FindObjectsByType<AudioListener>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (l != null) l.enabled = false;
            }
            var rig = new GameObject("AudioListenerRig");
            rig.transform.SetParent(transform, false);
            rig.AddComponent<AudioListener>();
            listenerRig = rig.transform;

            musicSource = CreateSource("Music", false, true);
            insideSource = CreateSource("AmbienceInside", false, true);
            doorSource = CreateSource("AmbienceDoor", true, true);
            sfxSource = CreateSource("Sfx", false, false);

            clickClip = Resources.Load<AudioClip>("Audio/sfx_click");
            crossClip = Resources.Load<AudioClip>("Audio/sfx_portal_cross");
            openClip = Resources.Load<AudioClip>("Audio/sfx_portal_open");
            menuClip = Resources.Load<AudioClip>("Audio/music_menu");

            AudioListener.volume = SoundOn ? 1f : 0f;

            PortalController.InsideChanged += OnInsideChanged;
            PortalController.PortalSpawned += OnPortalSpawned;
        }

        private void OnDestroy()
        {
            PortalController.InsideChanged -= OnInsideChanged;
            PortalController.PortalSpawned -= OnPortalSpawned;
        }

        private AudioSource CreateSource(string sourceName, bool spatial, bool loop)
        {
            var go = new GameObject(sourceName);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = loop;
            s.volume = 0f;
            s.spatialBlend = spatial ? 1f : 0f;
            if (spatial)
            {
                s.rolloffMode = AudioRolloffMode.Logarithmic;
                s.minDistance = 1.2f;
                s.maxDistance = 25f;
                s.spread = 120f;
                s.dopplerLevel = 0f;
            }
            return s;
        }

        // ------------------------------------------------------------ public API

        public void SetSoundOn(bool on)
        {
            SoundOn = on;
            PlayerPrefs.SetInt(PrefKey, on ? 1 : 0);
            PlayerPrefs.Save();
            AudioListener.volume = on ? 1f : 0f;
        }

        public void EnterMenu()
        {
            inWorld = false;
            playerInside = false;
            doorAnchor = null;
            if (menuClip != null && musicSource.clip != menuClip)
            {
                musicSource.clip = menuClip;
            }
            if (musicSource.clip != null && !musicSource.isPlaying) musicSource.Play();
            musicTarget = 0.7f;
            insideTarget = 0f;
            doorTarget = 0f;
        }

        public void EnterWorld(string envId)
        {
            inWorld = true;
            playerInside = false;
            musicTarget = 0f;

            string clipName = EnvironmentProfiles.Get(envId).ambienceClip;
            if (currentAmbienceId != clipName)
            {
                AudioClip clip = Resources.Load<AudioClip>("Audio/" + clipName);
                currentAmbienceId = clipName;
                insideSource.Stop();
                doorSource.Stop();
                insideSource.clip = clip;
                doorSource.clip = clip;
            }
            if (insideSource.clip != null)
            {
                if (!insideSource.isPlaying) insideSource.Play();
                if (!doorSource.isPlaying)
                {
                    doorSource.Play();
                    doorSource.timeSamples = insideSource.timeSamples;
                }
            }
            // Before the door is placed you get a soft preview of the world
            insideTarget = 0.3f;
            doorTarget = 0f;
        }

        public void PlayClick()
        {
            if (clickClip != null) sfxSource.PlayOneShot(clickClip, 0.55f);
        }

        public void PlayPortalOpen()
        {
            if (openClip != null) sfxSource.PlayOneShot(openClip, 0.8f);
        }

        private readonly System.Collections.Generic.Dictionary<string, AudioClip> extraClips = new System.Collections.Generic.Dictionary<string, AudioClip>();

        /// <summary>One-shot sound from Resources/Audio (e.g. "sfx_key_unlock").</summary>
        public void PlaySfx(string clipName, float volume = 0.9f)
        {
            if (sfxSource == null || string.IsNullOrEmpty(clipName)) return;
            if (!extraClips.TryGetValue(clipName, out var clip))
            {
                clip = Resources.Load<AudioClip>("Audio/" + clipName);
                extraClips[clipName] = clip;
            }
            if (clip != null) sfxSource.PlayOneShot(clip, volume);
        }

        // ------------------------------------------------------------ portal events

        private void OnPortalSpawned(PortalController portal)
        {
            if (portal == null) return;
            doorAnchor = portal.Doorway;
            PlayPortalOpen();
            if (inWorld)
            {
                insideTarget = 0f;
                doorTarget = 1f;
            }
        }

        private void OnInsideChanged(bool inside)
        {
            playerInside = inside;
            if (crossClip != null) sfxSource.PlayOneShot(crossClip, 0.9f);
            if (!inWorld) return;
            insideTarget = inside ? 1f : 0f;
            doorTarget = inside ? 0f : 1f;
        }

        // ------------------------------------------------------------ update

        private void LateUpdate()
        {
            Camera cam = ARModeManager.Instance != null && ARModeManager.Instance.IsCameraSessionActive
                ? ARModeManager.Instance.ActiveCamera
                : null;
            if (cam != null)
            {
                listenerRig.SetPositionAndRotation(cam.transform.position, cam.transform.rotation);
            }
            else
            {
                listenerRig.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            }

            if (doorAnchor != null)
            {
                doorSource.transform.position = doorAnchor.position;
            }
            else if (inWorld && doorTarget > 0f)
            {
                doorTarget = 0f;
                insideTarget = playerInside ? 1f : 0.3f;
            }

            float dt = Time.unscaledDeltaTime;
            musicSource.volume = Mathf.MoveTowards(musicSource.volume, musicTarget, dt * 0.45f);
            insideSource.volume = Mathf.MoveTowards(insideSource.volume, insideTarget, dt * 0.8f);
            doorSource.volume = Mathf.MoveTowards(doorSource.volume, doorTarget, dt * 0.8f);

            if (musicSource.isPlaying && musicTarget <= 0f && musicSource.volume <= 0.001f) musicSource.Pause();
            if (!musicSource.isPlaying && musicTarget > 0f && musicSource.clip != null) musicSource.UnPause();
            if (!inWorld && insideSource.isPlaying && insideSource.volume <= 0.001f && doorSource.volume <= 0.001f)
            {
                insideSource.Stop();
                doorSource.Stop();
            }
        }
    }
}

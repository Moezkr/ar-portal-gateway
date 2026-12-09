using UnityEngine;

namespace ARPortal
{
    /// <summary>
    /// Boots app-wide services without needing to regenerate the scene:
    /// high-end graphics settings, audio manager, never-sleep screen.
    /// </summary>
    public static class AppBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            QualityBooster.ApplyHighEnd();
            AmbientAudioManager.Ensure();

            var go = new GameObject("Quality Booster");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<QualityBooster>();
        }
    }

}

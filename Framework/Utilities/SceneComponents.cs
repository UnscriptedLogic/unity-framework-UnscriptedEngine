using UnityEngine;
using UnityEngine.SceneManagement;

namespace UnscriptedEngine
{
    public static class SceneComponents
    {
        public static T FindActive<T>(Scene scene) where T : class
        {
            if (!scene.IsValid() || !scene.isLoaded) return null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (T candidate in root.GetComponentsInChildren<T>())
                {
                    if (candidate is Behaviour behaviour && behaviour.isActiveAndEnabled)
                        return candidate;
                }
            }
            return null;
        }
    }
}

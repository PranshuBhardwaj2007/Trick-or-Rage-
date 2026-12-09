using UnityEngine;

namespace TrickOrRage
{
    public sealed class BootLoader : MonoBehaviour
    {
        private void Start() => GameManager.Instance.Stages.LoadScene(GameScenes.Title);
    }
}

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TrickOrRage
{
    public sealed class MenuActions : MonoBehaviour
    {
        [SerializeField] private Button firstSelected;
        private void Start()
        {
            if (firstSelected != null && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(firstSelected.gameObject);
        }
        public void StageSelect() => GameManager.Instance.Stages.LoadScene(GameScenes.StageSelect);
        public void Title() => GameManager.Instance.Stages.LoadScene(GameScenes.Title);
        public void Stage01() => GameManager.Instance.Stages.LoadStage(1);
        public void Stage02() => GameManager.Instance.Stages.LoadStage(2);
        public void Stage03() => GameManager.Instance.Stages.LoadStage(3);
        public void Retry() => GameManager.Instance.Stages.LoadStage(GameManager.Instance.Stages.CurrentStageNumber);
    }
}

using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

namespace LightWalk.Gameplay
{
    /// <summary>
    /// UI 버튼에 붙이면 클릭 시 현재 씬을 리로드(처음부터 다시).
    /// onClick을 코드로 연결하므로 인스펙터 수동 와이어링이 필요 없다.
    /// </summary>
    [RequireComponent(typeof(Button))]
    public class RestartButton : MonoBehaviour
    {
        void Start()
        {
            GetComponent<Button>().onClick.AddListener(Restart);
        }

        public void Restart()
        {
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
    }
}

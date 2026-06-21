using UnityEngine;
using UnityEngine.SceneManagement;

public class SceneNavigator : MonoBehaviour
{
    public void LoadTopScene()
    {
        SceneManager.LoadScene("TopScene");
    }

    public void LoadSongSelectScene()
    {
        SceneManager.LoadScene("SongSelectScene");
    }

    public void LoadScoreScene()
    {
        SceneManager.LoadScene("ScoreScene");
    }

    public void QuitApplication()
    {
        Application.Quit();
    }
}

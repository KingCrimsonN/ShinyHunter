using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public class MapManager : MonoBehaviour
{
    [SerializeField]
    private Image[] mapPoints;
    private int sceneIndex;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void OnEnable()
    {
        sceneIndex = SceneManager.GetActiveScene().buildIndex - 1;
        for (int i = 0; i < mapPoints.Length; i++)
        {
            if (i == sceneIndex)
            {
                mapPoints[i].color = new Color(255f, 255f, 255f, 1f);
            }
            else
            {
                mapPoints[i].color = new Color(255f, 255f, 255f, 0f);
            }
        }
    }

    // Update is called once per frame
    void Update()
    {

    }
}

using UnityEngine;
using UnityEngine.Networking;
using System.Collections;

public class NetlifyService : MonoBehaviour
{
    public static NetlifyService Instance;

    [Header("Netlify Config")]
    public string netlifySiteId = "your-site-id";
    public string netlifyAccessToken = "your-access-token";

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else
        {
            Destroy(gameObject);
        }
    }

    public void TriggerBuild()
    {
        StartCoroutine(PostBuildRequest());
    }

    private IEnumerator PostBuildRequest()
    {
        string url = $"https://api.netlify.com/api/v1/sites/{netlifySiteId}/builds";
        using (UnityWebRequest request = new UnityWebRequest(url, "POST"))
        {
            request.SetRequestHeader("Authorization", $"Bearer {netlifyAccessToken}");
            request.downloadHandler = new DownloadHandlerBuffer();

            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError($"Netlify Error: {request.error}");
            }
            else
            {
                Debug.Log("Netlify Build Triggered: " + request.downloadHandler.text);
            }
        }
    }
}
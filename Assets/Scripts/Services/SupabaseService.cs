using UnityEngine;
using UnityEngine.Networking;
using System.Collections;

public class SupabaseService : MonoBehaviour
{
    public static SupabaseService Instance;

    [Header("Supabase Config")]
    public string supabaseUrl = "https://your-project.supabase.co";
    public string supabaseAnonKey = "your-anon-key";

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

    public void SavePlayerData(string playerId, string data)
    {
        StartCoroutine(PostRequest("rest/v1/player_data", data));
    }

    private IEnumerator PostRequest(string endpoint, string jsonData)
    {
        string url = $"{supabaseUrl}/{endpoint}";
        using (UnityWebRequest request = new UnityWebRequest(url, "POST"))
        {
            byte[] bodyRaw = System.Text.Encoding.UTF8.GetBytes(jsonData);
            request.uploadHandler = new UploadHandlerRaw(bodyRaw);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("apikey", supabaseAnonKey);
            request.SetRequestHeader("Authorization", $"Bearer {supabaseAnonKey}");

            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError($"Supabase Error: {request.error}");
            }
            else
            {
                Debug.Log("Supabase Success: " + request.downloadHandler.text);
            }
        }
    }
}
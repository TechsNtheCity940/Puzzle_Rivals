using UnityEngine;
using UnityEditor;

public class BackendConfigWindow : EditorWindow
{
    private string supabaseUrl;
    private string supabaseAnonKey;
    private string netlifySiteId;
    private string netlifyAccessToken;

    [MenuItem("Puzzle Rivals/Backend Configuration")]
    public static void ShowWindow()
    {
        GetWindow<BackendConfigWindow>("Backend Config");
    }

    private void OnEnable()
    {
        // Load existing values from services in the scene if possible
        var supabase = FindObjectOfType<SupabaseService>();
        if (supabase != null)
        {
            supabaseUrl = supabase.supabaseUrl;
            supabaseAnonKey = supabase.supabaseAnonKey;
        }

        var netlify = FindObjectOfType<NetlifyService>();
        if (netlify != null)
        {
            netlifySiteId = netlify.netlifySiteId;
            netlifyAccessToken = netlify.netlifyAccessToken;
        }
    }

    private void OnGUI()
    {
        GUILayout.Label("Supabase Settings", EditorStyles.boldLabel);
        supabaseUrl = EditorGUILayout.TextField("Supabase URL", supabaseUrl);
        supabaseAnonKey = EditorGUILayout.PasswordField("Anon Key", supabaseAnonKey);

        if (GUILayout.Button("Save Supabase Config"))
        {
            var supabase = FindObjectOfType<SupabaseService>();
            if (supabase != null)
            {
                Undo.RecordObject(supabase, "Save Supabase Config");
                supabase.supabaseUrl = supabaseUrl;
                supabase.supabaseAnonKey = supabaseAnonKey;
                EditorUtility.SetDirty(supabase);
                Debug.Log("Supabase configuration saved.");
            }
            else
            {
                Debug.LogWarning("SupabaseService not found in the active scene.");
            }
        }

        EditorGUILayout.Space();

        GUILayout.Label("Netlify Settings", EditorStyles.boldLabel);
        netlifySiteId = EditorGUILayout.TextField("Site ID", netlifySiteId);
        netlifyAccessToken = EditorGUILayout.PasswordField("Access Token", netlifyAccessToken);

        if (GUILayout.Button("Save Netlify Config"))
        {
            var netlify = FindObjectOfType<NetlifyService>();
            if (netlify != null)
            {
                Undo.RecordObject(netlify, "Save Netlify Config");
                netlify.netlifySiteId = netlifySiteId;
                netlify.netlifyAccessToken = netlifyAccessToken;
                EditorUtility.SetDirty(netlify);
                Debug.Log("Netlify configuration saved.");
            }
            else
            {
                Debug.LogWarning("NetlifyService not found in the active scene.");
            }
        }

        EditorGUILayout.Space();

        if (GUILayout.Button("Trigger Netlify Build", GUILayout.Height(40)))
        {
            var netlify = FindObjectOfType<NetlifyService>();
            if (netlify != null)
            {
                netlify.TriggerBuild();
                Debug.Log("Netlify build triggered.");
            }
            else
            {
                Debug.LogWarning("NetlifyService not found in the active scene.");
            }
        }
    }
}

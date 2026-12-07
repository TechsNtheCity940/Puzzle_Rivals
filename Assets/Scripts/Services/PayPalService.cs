using UnityEngine;
using System;

public class PayPalService : MonoBehaviour
{
    private static PayPalService instance;

    public static PayPalService Instance
    {
        get
        {
            if (instance == null)
                instance = FindFirstObjectByType<PayPalService>();
            if (instance == null)
                instance = new GameObject("PayPalService").AddComponent<PayPalService>();
            return instance;
        }
    }

    private void Awake()
    {
        if (instance == null)
        {
            instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else if (instance != this)
        {
            Destroy(gameObject);
        }
    }

    public void InitiatePayment(float amount, string description, Action<bool> callback)
    {
        Debug.Log($"Initiating PayPal payment: ${amount} for {description}");
        
        // Simulating external browser call or SDK window
        // In a real scenario, you'd use Application.OpenURL or a specific SDK
        
        // Simulating success for development
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        StartCoroutine(SimulatePaymentProcess(callback));
#else
        Debug.LogWarning("Real-money checkout is not available in this build.");
        callback?.Invoke(false);
#endif
    }

    private System.Collections.IEnumerator SimulatePaymentProcess(Action<bool> callback)
    {
        yield return new WaitForSeconds(2f);
        callback?.Invoke(true);
    }
}

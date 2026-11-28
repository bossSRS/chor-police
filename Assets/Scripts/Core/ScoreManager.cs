// ScoreManager.cs
// Author: Sadikur Rahman
// Description: Manages scoring configuration and provides access to ScoreConfig.

using UnityEngine;

public class ScoreManager : BaseManager
{
    public static ScoreManager Instance;

    [Header("Score Configuration")]
    public ScoreConfig Config;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);

        EnsureConfig();
    }

    public override void Init()
    {
        Debug.Log("ScoreManager Init()");
        EnsureConfig();
    }

    private void EnsureConfig()
    {
        if (Config != null) return;

        Config = Resources.Load<ScoreConfig>("ScoreConfig");
        if (Config != null)
        {
            Debug.Log("ScoreManager: Loaded ScoreConfig from Resources");
        }
        else
        {
            Debug.LogWarning("ScoreConfig not assigned to ScoreManager. Creating runtime default ScoreConfig.");
            Config = ScriptableObject.CreateInstance<ScoreConfig>();
        }
    }
}

// UIManager.cs
// Author: Sadikur Rahman
// Description: Controls the persistent top-down Table View, on-table chit animations, and popup overlays.

using UnityEngine;
using UnityEngine.UIElements;
using System.Collections.Generic;
using System.Linq;

public class UIManager : MonoBehaviour
{
    public static UIManager Instance;

    public UIDocument uiDocument;

    [Header("Base Table View")]
    public VisualTreeAsset gameTableAsset;

    [Header("Popup Overlays (Over Table View)")]
    public VisualTreeAsset mainMenuAsset;
    public VisualTreeAsset matchSetupAsset;
    public VisualTreeAsset howToPlayAsset;
    public VisualTreeAsset roleRevealAsset;
    public VisualTreeAsset policePickAsset;
    public VisualTreeAsset revealResultAsset;
    public VisualTreeAsset scoreboardAsset;
    public VisualTreeAsset gameOverAsset;
    public VisualTreeAsset pauseAsset;

    private VisualElement _root;
    private VisualElement _popupLayer;
    private VisualElement _tableStage;
    private VisualElement _boardAssembly;
    private VisualElement _ludoBoard;
    private VisualElement[] _chits = new VisualElement[4];
    private IVisualElementScheduledItem _shuffleAnimTask;
    private int _shuffleTick;
    private PlayerData _selectedSuspect;
    private float _boardSize = 480f;
    private bool _chitsAtCorners = false;

    // Match setup selections
    private string _pendingPlayerName = "Player";
    private int _pendingRounds = 10;
    private float _pendingAIDifficulty = 0.35f;

    // Normalized (0..1) board coordinates so chits scale with any screen size
    private static readonly Vector2[] CenterClusterRatios = new Vector2[]
    {
        new Vector2(0.41f, 0.41f),
        new Vector2(0.495f, 0.41f),
        new Vector2(0.41f, 0.495f),
        new Vector2(0.495f, 0.495f)
    };

    // Centered on the 4 colored corner pads of the board, adjacent to the outside avatars
    private static readonly Vector2[] CornerChitRatios = new Vector2[]
    {
        new Vector2(0.148f, 0.755f), // Seat 0: Bottom-Left (Human)
        new Vector2(0.148f, 0.148f), // Seat 1: Top-Left (AI 1)
        new Vector2(0.755f, 0.148f), // Seat 2: Top-Right (AI 2)
        new Vector2(0.755f, 0.755f)  // Seat 3: Bottom-Right (AI 3)
    };

    private static readonly string[] RoleImageClasses =
    {
        "role-img-police", "role-img-chor", "role-img-babu", "role-img-dakat", "role-img-hidden"
    };

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);

        if (uiDocument != null)
            _root = uiDocument.rootVisualElement;

        EnsureEditorFallbackAssets();
    }

    private void EnsureEditorFallbackAssets()
    {
#if UNITY_EDITOR
        if (gameTableAsset == null)
            gameTableAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/GameTableUI.uxml");
        if (mainMenuAsset == null)
            mainMenuAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/MainMenuUI.uxml");
        if (matchSetupAsset == null)
            matchSetupAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/MatchSetupUI.uxml");
        if (howToPlayAsset == null)
            howToPlayAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/HowToPlayUI.uxml");
        if (roleRevealAsset == null)
            roleRevealAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/RoleRevealUI.uxml");
        if (policePickAsset == null)
            policePickAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/PolicePickUI.uxml");
        if (revealResultAsset == null)
            revealResultAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/ResultOverlayUI.uxml");
        if (scoreboardAsset == null)
            scoreboardAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/ScoreboardUI.uxml");
        if (gameOverAsset == null)
            gameOverAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/GameOverUI.uxml");
        if (pauseAsset == null)
            pauseAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/PauseUI.uxml");
#endif
    }

    private void Start()
    {
        if (GameStateManager.Instance != null)
        {
            GameStateManager.Instance.OnStateChanged += HandleStateChange;
        }

        MountTableBase();
        HandleStateChange(GameStateManager.Instance != null ? GameStateManager.Instance.CurrentState : GameState.Menu);
    }

    private void OnDestroy()
    {
        StopShuffleAnimation();
        if (GameStateManager.Instance != null)
        {
            GameStateManager.Instance.OnStateChanged -= HandleStateChange;
        }
    }

    private void MountTableBase()
    {
        if (_root == null || gameTableAsset == null) return;

        _root.Clear();
        gameTableAsset.CloneTree(_root);
        foreach (var child in _root.Children())
        {
            child.style.flexGrow = 1;
        }

        _popupLayer = _root.Q<VisualElement>("popup-layer");
        _tableStage = _root.Q<VisualElement>("table-stage");
        _boardAssembly = _root.Q<VisualElement>("board-assembly");
        _ludoBoard = _root.Q<VisualElement>("ludo-board");

        if (_tableStage != null)
        {
            _tableStage.RegisterCallback<GeometryChangedEvent>(evt => UpdateResponsiveLayout());
        }
        _root.RegisterCallback<GeometryChangedEvent>(evt => UpdateResponsiveLayout());

        for (int i = 0; i < 4; i++)
        {
            _chits[i] = _root.Q<VisualElement>($"table-chit-{i}");
            var avatar = _root.Q<VisualElement>($"avatar-{i}");
            if (avatar != null)
            {
                avatar.AddToClassList($"avatar-img-{i}");
            }

            int seatIndex = i;
            var seat = _root.Q<VisualElement>($"seat-{i}");
            if (seat != null)
            {
                seat.RegisterCallback<ClickEvent>(evt => OnCornerSeatClicked(seatIndex));
            }
        }

        var rulesBtn = _root.Q<Button>("btn-rules-hud");
        if (rulesBtn != null)
            rulesBtn.clicked += () => ShowPopup(howToPlayAsset, SetupHowToPlayPopup);

        var pauseBtn = _root.Q<Button>("btn-pause");
        if (pauseBtn != null)
            pauseBtn.clicked += () => ShowPopup(pauseAsset, SetupPausePopup);

        UpdateResponsiveLayout();
        PositionChitsAtCenter();
    }

    private void UpdateResponsiveLayout()
    {
        if (_root == null) return;

        bool isCompact = false;
        float rootW = _root.resolvedStyle.width;
        float rootH = _root.resolvedStyle.height;
        if (!float.IsNaN(rootW) && !float.IsNaN(rootH) && rootW > 0 && rootH > 0)
        {
            isCompact = rootW < 820f || rootH < 640f;
            _root.EnableInClassList("compact-ui", isCompact);
        }

        if (_tableStage != null && _ludoBoard != null)
        {
            float stageW = _tableStage.contentRect.width;
            float stageH = _tableStage.contentRect.height;
            if (!float.IsNaN(stageW) && !float.IsNaN(stageH) && stageW > 40f && stageH > 40f)
            {
                float seatsVerticalReserve = isCompact ? 132f : 176f;
                _boardSize = Mathf.Clamp(Mathf.Min(stageW - 12f, stageH - seatsVerticalReserve), 220f, 540f);
                if (_boardAssembly != null)
                {
                    _boardAssembly.style.width = _boardSize;
                }
                _ludoBoard.style.width = _boardSize;
                _ludoBoard.style.height = _boardSize;

                float chitSize = Mathf.Clamp(_boardSize * 0.095f, 28f, 60f);
                for (int i = 0; i < 4; i++)
                {
                    if (_chits[i] == null) continue;
                    _chits[i].style.width = chitSize;
                    _chits[i].style.height = chitSize;
                }

                if (_shuffleAnimTask == null)
                {
                    if (_chitsAtCorners) PlaceChitsAtCorners();
                    else PositionChitsAtCenter();
                }
            }
        }
    }

    private void HandleStateChange(GameState newState)
    {
        if (_root == null) return;
        if (_popupLayer == null) MountTableBase();

        StopShuffleAnimation();
        ClearPopup();
        SyncTableState(newState);

        switch (newState)
        {
            case GameState.Menu:
                ShowPopup(mainMenuAsset, SetupMainMenu);
                break;

            case GameState.Shuffling:
                StartOnTableShuffleAndDeal();
                break;

            case GameState.RoleReveal:
                PlaceChitsAtCorners();
                ShowPopup(roleRevealAsset, SetupRoleReveal);
                break;

            case GameState.PolicePick:
                PlaceChitsAtCorners();
                ShowPopup(policePickAsset, SetupPolicePick, blockTableClicks: false);
                break;

            case GameState.RevealResult:
                PlaceChitsAtCorners();
                ShowRevealResultPopup(
                    GameManager.Instance.DidPoliceWin,
                    GameManager.Instance.PickedTarget,
                    GameManager.Instance.CurrentTarget
                );
                break;

            case GameState.Scorecard:
                PlaceChitsAtCorners();
                ShowPopup(scoreboardAsset, SetupScoreboard);
                break;

            case GameState.GameOver:
                ShowPopup(gameOverAsset, SetupGameOver);
                break;
        }
    }

    private void ShowPopup(VisualTreeAsset asset, System.Action setupAction, bool blockTableClicks = true)
    {
        if (_popupLayer == null || asset == null) return;

        _popupLayer.Clear();
        _popupLayer.style.display = DisplayStyle.Flex;
        _popupLayer.pickingMode = blockTableClicks ? PickingMode.Position : PickingMode.Ignore;

        var instance = asset.CloneTree();
        instance.style.position = Position.Absolute;
        instance.style.left = 0;
        instance.style.right = 0;
        instance.style.top = 0;
        instance.style.bottom = 0;
        if (!blockTableClicks)
        {
            instance.pickingMode = PickingMode.Ignore;
        }

        _popupLayer.Add(instance);
        setupAction?.Invoke();
    }

    private void ClearPopup()
    {
        if (_popupLayer == null) return;
        _popupLayer.Clear();
        _popupLayer.style.display = DisplayStyle.None;
    }

    #region Table Sync & Chit Animations

    private void SyncTableState(GameState state)
    {
        if (GameManager.Instance == null) return;

        bool inMatch = state != GameState.Menu;

        var topBar = _root.Q<VisualElement>("hud-top-bar");
        if (topBar != null)
            topBar.style.display = inMatch ? DisplayStyle.Flex : DisplayStyle.None;

        var roundLbl = _root.Q<Label>("lbl-round-counter");
        if (roundLbl != null)
            roundLbl.text = $"Round {Mathf.Max(1, GameManager.Instance.CurrentRound)} / {GameManager.Instance.TotalRounds}";

        var targetLbl = _root.Q<Label>("lbl-current-target");
        if (targetLbl != null)
        {
            RoleType target = GameManager.Instance.CurrentTarget;
            targetLbl.text = $"Target: {target}";
            targetLbl.RemoveFromClassList("role-chor");
            targetLbl.RemoveFromClassList("role-dakat");
            targetLbl.AddToClassList(target == RoleType.CHOR ? "role-chor" : "role-dakat");
        }

        var statusLbl = _root.Q<Label>("lbl-table-status");
        if (statusLbl != null)
        {
            statusLbl.text = state switch
            {
                GameState.Menu => "Chor Police Table",
                GameState.Shuffling => "Shuffling Chits...",
                GameState.RoleReveal => "Chits Dealt!",
                GameState.PolicePick => GameManager.Instance.PolicePlayer != null && !GameManager.Instance.PolicePlayer.IsAI
                    ? $"Arrest the {GameManager.Instance.CurrentTarget}!"
                    : "Police is deliberating...",
                GameState.RevealResult => GameManager.Instance.DidPoliceWin ? "Target Arrested!" : "Wrong Arrest!",
                GameState.Scorecard => "Round Complete",
                GameState.GameOver => "Match Finished",
                _ => "Chor Police"
            };
        }

        var players = GameManager.Instance.Players;
        for (int i = 0; i < players.Count && i < 4; i++)
        {
            var seat = _root.Q<VisualElement>($"seat-{i}");
            if (seat == null) continue;

            seat.RemoveFromClassList("seat--selectable");
            seat.RemoveFromClassList("seat--selected");
            seat.RemoveFromClassList("seat--police");

            var nameLbl = seat.Q<Label>($"lbl-name-{i}");
            if (nameLbl != null) nameLbl.text = players[i].Name;

            var scoreLbl = seat.Q<Label>($"lbl-score-{i}");
            if (scoreLbl != null) scoreLbl.text = $"{players[i].Score} pts";

            var deltaLbl = seat.Q<Label>($"lbl-delta-{i}");
            if (deltaLbl != null)
            {
                bool showDelta = (state == GameState.RevealResult || state == GameState.Scorecard) && players[i].LastRoundPoints > 0;
                deltaLbl.style.display = showDelta ? DisplayStyle.Flex : DisplayStyle.None;
                if (showDelta) deltaLbl.text = $"+{players[i].LastRoundPoints}";
            }

            bool showRole =
                state == GameState.RevealResult ||
                state == GameState.Scorecard ||
                (state != GameState.Menu && state != GameState.Shuffling && !players[i].IsAI) ||
                (state == GameState.PolicePick && players[i].Role == RoleType.POLICE);

            if (state == GameState.PolicePick && players[i].Role == RoleType.POLICE)
            {
                seat.AddToClassList("seat--police");
            }

            var roleIcon = seat.Q<VisualElement>($"icon-role-{i}");
            var roleLbl = seat.Q<Label>($"lbl-role-{i}");
            if (showRole)
            {
                SetRoleIconClass(roleIcon, players[i].Role);
                if (roleLbl != null) roleLbl.text = players[i].Role.ToString();
            }
            else
            {
                SetHiddenRoleIconClass(roleIcon);
                if (roleLbl != null) roleLbl.text = state == GameState.Shuffling ? "Dealing" : "Hidden";
            }
        }
    }

    private void StartOnTableShuffleAndDeal()
    {
        _shuffleTick = 0;
        PositionChitsAtCenter();

        // Phase 1 (0..1.4s): Shuffle chits in the center arena on the table
        // Phase 2 (1.4s..2.2s): Move chits toward the 4 adjacent corner player avatars
        _shuffleAnimTask = _root.schedule.Execute(() =>
        {
            _shuffleTick++;
            if (_shuffleTick <= 8)
            {
                float jitterScale = _boardSize * 0.025f;
                for (int i = 0; i < 4; i++)
                {
                    if (_chits[i] == null) continue;
                    int slot = (i + _shuffleTick) % 4;
                    float jitterX = Random.Range(-jitterScale, jitterScale);
                    float jitterY = Random.Range(-jitterScale, jitterScale);
                    _chits[i].style.left = CenterClusterRatios[slot].x * _boardSize + jitterX;
                    _chits[i].style.top = CenterClusterRatios[slot].y * _boardSize + jitterY;
                    _chits[i].style.rotate = new Rotate(Random.Range(-25f, 25f));
                }
            }
            else if (_shuffleTick == 9)
            {
                var statusLbl = _root.Q<Label>("lbl-table-status");
                if (statusLbl != null) statusLbl.text = "Dealing Chits to Players...";
                PlaceChitsAtCorners();
            }
        }).Every(160);
    }

    private void StopShuffleAnimation()
    {
        if (_shuffleAnimTask != null)
        {
            _shuffleAnimTask.Pause();
            _shuffleAnimTask = null;
        }
    }

    private void PositionChitsAtCenter()
    {
        _chitsAtCorners = false;
        for (int i = 0; i < 4; i++)
        {
            if (_chits[i] == null) continue;
            _chits[i].style.display = DisplayStyle.Flex;
            _chits[i].style.left = CenterClusterRatios[i].x * _boardSize;
            _chits[i].style.top = CenterClusterRatios[i].y * _boardSize;
            _chits[i].style.rotate = new Rotate((i - 1.5f) * 8f);
        }
    }

    private void PlaceChitsAtCorners()
    {
        _chitsAtCorners = true;
        for (int i = 0; i < 4; i++)
        {
            if (_chits[i] == null) continue;
            _chits[i].style.display = DisplayStyle.Flex;
            _chits[i].style.left = CornerChitRatios[i].x * _boardSize;
            _chits[i].style.top = CornerChitRatios[i].y * _boardSize;
            _chits[i].style.rotate = new Rotate(0f);
        }
    }

    #endregion

    #region Popup Setups

    private void SetupMainMenu()
    {
        var noticeLbl = _popupLayer.Q<Label>("lbl-menu-notice");

        var startBtn = _popupLayer.Q<Button>("btn-singleplayer");
        if (startBtn != null)
            startBtn.clicked += () => ShowPopup(matchSetupAsset, SetupMatchSetup);

        var rulesBtn = _popupLayer.Q<Button>("btn-how-to-play");
        if (rulesBtn != null)
            rulesBtn.clicked += () => ShowPopup(howToPlayAsset, SetupHowToPlayPopup);

        var mpBtn = _popupLayer.Q<Button>("btn-multiplayer");
        if (mpBtn != null && noticeLbl != null)
            mpBtn.clicked += () => { noticeLbl.text = "Online Multiplayer is planned for Phase 2!"; noticeLbl.style.display = DisplayStyle.Flex; };

        var localBtn = _popupLayer.Q<Button>("btn-local");
        if (localBtn != null && noticeLbl != null)
            localBtn.clicked += () => { noticeLbl.text = "Local Wi-Fi/Bluetooth is planned for Phase 3!"; noticeLbl.style.display = DisplayStyle.Flex; };

        var quitBtn = _popupLayer.Q<Button>("btn-quit");
        if (quitBtn != null)
            quitBtn.clicked += () => Application.Quit();
    }

    private void SetupMatchSetup()
    {
        var nameField = _popupLayer.Q<TextField>("txt-player-name");
        if (nameField != null) nameField.value = _pendingPlayerName;

        var r5 = _popupLayer.Q<Button>("btn-rounds-5");
        var r10 = _popupLayer.Q<Button>("btn-rounds-10");
        void RefreshRoundChips()
        {
            r5?.EnableInClassList("btn-chip--active", _pendingRounds == 5);
            r10?.EnableInClassList("btn-chip--active", _pendingRounds == 10);
        }
        RefreshRoundChips();
        if (r5 != null) r5.clicked += () => { _pendingRounds = 5; RefreshRoundChips(); };
        if (r10 != null) r10.clicked += () => { _pendingRounds = 10; RefreshRoundChips(); };

        var dEasy = _popupLayer.Q<Button>("btn-diff-easy");
        var dNormal = _popupLayer.Q<Button>("btn-diff-normal");
        var dHard = _popupLayer.Q<Button>("btn-diff-hard");
        void RefreshDiffChips()
        {
            dEasy?.EnableInClassList("btn-chip--active", Mathf.Approximately(_pendingAIDifficulty, 0.2f));
            dNormal?.EnableInClassList("btn-chip--active", Mathf.Approximately(_pendingAIDifficulty, 0.35f));
            dHard?.EnableInClassList("btn-chip--active", Mathf.Approximately(_pendingAIDifficulty, 0.65f));
        }
        RefreshDiffChips();
        if (dEasy != null) dEasy.clicked += () => { _pendingAIDifficulty = 0.2f; RefreshDiffChips(); };
        if (dNormal != null) dNormal.clicked += () => { _pendingAIDifficulty = 0.35f; RefreshDiffChips(); };
        if (dHard != null) dHard.clicked += () => { _pendingAIDifficulty = 0.65f; RefreshDiffChips(); };

        var backBtn = _popupLayer.Q<Button>("btn-back-menu");
        if (backBtn != null)
            backBtn.clicked += () => ShowPopup(mainMenuAsset, SetupMainMenu);

        var startBtn = _popupLayer.Q<Button>("btn-start-match");
        if (startBtn != null)
        {
            startBtn.clicked += () =>
            {
                if (nameField != null && !string.IsNullOrWhiteSpace(nameField.value))
                    _pendingPlayerName = nameField.value.Trim();

                if (AIManager.Instance != null)
                    AIManager.Instance.SetDifficulty(_pendingAIDifficulty);

                GameStateManager.Instance.StartGame(_pendingPlayerName, _pendingRounds);
            };
        }
    }

    private void SetupHowToPlayPopup()
    {
        var closeBtn = _popupLayer.Q<Button>("btn-close-rules");
        if (closeBtn != null)
        {
            closeBtn.clicked += () =>
            {
                if (GameStateManager.Instance != null && GameStateManager.Instance.CurrentState == GameState.Menu)
                    ShowPopup(mainMenuAsset, SetupMainMenu);
                else
                    RestoreActiveStatePopup();
            };
        }
    }

    private void SetupPausePopup()
    {
        var resumeBtn = _popupLayer.Q<Button>("btn-resume");
        if (resumeBtn != null)
            resumeBtn.clicked += RestoreActiveStatePopup;

        var restartBtn = _popupLayer.Q<Button>("btn-restart");
        if (restartBtn != null)
            restartBtn.clicked += () => GameStateManager.Instance.StartGame(_pendingPlayerName, _pendingRounds);

        var menuBtn = _popupLayer.Q<Button>("btn-pause-menu");
        if (menuBtn != null)
            menuBtn.clicked += () => GameStateManager.Instance.ReturnToMenu();
    }

    private void RestoreActiveStatePopup()
    {
        if (GameStateManager.Instance == null)
        {
            ClearPopup();
            return;
        }

        HandleStateChange(GameStateManager.Instance.CurrentState);
    }

    private void SetupRoleReveal()
    {
        var player = GameManager.Instance.HumanPlayer;
        if (player == null) return;

        var roleLbl = _popupLayer.Q<Label>("lbl-assigned-role");
        if (roleLbl != null) roleLbl.text = $"YOU ARE: {player.Role}";

        var iconEl = _popupLayer.Q<VisualElement>("icon-assigned-role");
        SetRoleIconClass(iconEl, player.Role);

        var objLbl = _popupLayer.Q<Label>("lbl-role-objective");
        if (objLbl != null)
        {
            RoleType target = GameManager.Instance.CurrentTarget;
            objLbl.text = player.Role switch
            {
                RoleType.POLICE => $"Catch the {target} on the table!",
                RoleType.BABU => "Stay calm — Babu earns 1000 pts.",
                RoleType.CHOR => target == RoleType.CHOR ? "You are the Target! Don't get caught!" : "Safe this round (Target is DAKAT).",
                RoleType.DAKAT => target == RoleType.DAKAT ? "You are the Target! Don't get caught!" : "Safe this round (Target is CHOR).",
                _ => ""
            };
        }

        var continueBtn = _popupLayer.Q<Button>("btn-continue");
        if (continueBtn != null)
            continueBtn.clicked += () => GameStateManager.Instance.OnRoleRevealComplete();
    }

    private void SetupPolicePick()
    {
        var police = GameManager.Instance.PolicePlayer;
        if (police == null) return;

        bool isHumanPolice = !police.IsAI;
        var promptLbl = _popupLayer.Q<Label>("lbl-prompt");
        var confirmBtn = _popupLayer.Q<Button>("btn-confirm-arrest");

        if (confirmBtn != null) confirmBtn.SetEnabled(false);

        if (isHumanPolice)
        {
            _selectedSuspect = null;
            if (promptLbl != null) promptLbl.text = $"You are Police! Tap a corner seat to arrest the {GameManager.Instance.CurrentTarget}.";

            var players = GameManager.Instance.Players;
            for (int i = 0; i < players.Count && i < 4; i++)
            {
                if (players[i].Role == RoleType.POLICE) continue;

                var seat = _root.Q<VisualElement>($"seat-{i}");
                if (seat != null)
                {
                    seat.AddToClassList("seat--selectable");
                }
            }

            if (confirmBtn != null)
            {
                confirmBtn.style.display = DisplayStyle.Flex;
                confirmBtn.clicked += () =>
                {
                    if (_selectedSuspect != null)
                        GameStateManager.Instance.OnPolicePickComplete(_selectedSuspect);
                };
            }
        }
        else
        {
            if (promptLbl != null) promptLbl.text = $"{police.Name} is the Police and is choosing a suspect...";
            if (confirmBtn != null) confirmBtn.style.display = DisplayStyle.None;
        }
    }

    private void SetupScoreboard()
    {
        var container = _popupLayer.Q<VisualElement>("score-rows-container");
        if (container != null)
        {
            container.Clear();
            foreach (var p in GameManager.Instance.Players)
            {
                var row = new VisualElement();
                row.AddToClassList("scoreboard-row");

                var nameCell = new Label(p.Name); nameCell.AddToClassList("scoreboard-cell");
                var roleCell = new Label(p.Role.ToString()); roleCell.AddToClassList("scoreboard-cell");
                var roundCell = new Label($"+{p.LastRoundPoints}"); roundCell.AddToClassList("scoreboard-cell");
                var totalCell = new Label(p.Score.ToString()); totalCell.AddToClassList("scoreboard-cell");

                row.Add(nameCell);
                row.Add(roleCell);
                row.Add(roundCell);
                row.Add(totalCell);
                container.Add(row);
            }
        }

        var nextBtn = _popupLayer.Q<Button>("btn-next-round");
        if (nextBtn != null)
        {
            bool isLastRound = GameManager.Instance.CurrentRound >= GameManager.Instance.TotalRounds;
            nextBtn.text = isLastRound ? "Final Results" : "Next Round";
            nextBtn.clicked += () => GameStateManager.Instance.OnScorecardComplete();
        }
    }

    private void SetupGameOver()
    {
        var leaderboard = GameManager.Instance.GetLeaderboard();
        var winner = leaderboard.FirstOrDefault();

        var winnerLbl = _popupLayer.Q<Label>("lbl-winner");
        if (winnerLbl != null && winner != null) winnerLbl.text = $"{winner.Name} Wins!";

        var container = _popupLayer.Q<VisualElement>("final-score-rows-container");
        if (container != null)
        {
            container.Clear();
            for (int i = 0; i < leaderboard.Count; i++)
            {
                var p = leaderboard[i];
                var row = new VisualElement();
                row.AddToClassList("scoreboard-row");

                var rankCell = new Label($"#{i + 1}"); rankCell.AddToClassList("scoreboard-cell"); rankCell.style.width = Length.Percent(15);
                var nameCell = new Label(p.Name); nameCell.AddToClassList("scoreboard-cell"); nameCell.style.width = Length.Percent(45);
                var scoreCell = new Label(p.Score.ToString()); scoreCell.AddToClassList("scoreboard-cell"); scoreCell.style.width = Length.Percent(40); scoreCell.style.unityTextAlign = TextAnchor.MiddleRight;

                row.Add(rankCell);
                row.Add(nameCell);
                row.Add(scoreCell);
                container.Add(row);
            }
        }

        var playAgainBtn = _popupLayer.Q<Button>("btn-play-again");
        if (playAgainBtn != null)
            playAgainBtn.clicked += () => GameStateManager.Instance.StartGame(_pendingPlayerName, _pendingRounds);

        var mainMenuBtn = _popupLayer.Q<Button>("btn-main-menu");
        if (mainMenuBtn != null)
            mainMenuBtn.clicked += () => GameStateManager.Instance.ReturnToMenu();
    }

    #endregion

    private void OnCornerSeatClicked(int seatIndex)
    {
        if (GameStateManager.Instance == null || GameStateManager.Instance.CurrentState != GameState.PolicePick)
            return;

        var players = GameManager.Instance.Players;
        if (seatIndex < 0 || seatIndex >= players.Count) return;
        if (players[seatIndex].Role == RoleType.POLICE) return;

        var seat = _root.Q<VisualElement>($"seat-{seatIndex}");
        if (seat == null || !seat.ClassListContains("seat--selectable")) return;

        _root.Query<VisualElement>(className: "seat--selected").ForEach(el => el.RemoveFromClassList("seat--selected"));
        seat.AddToClassList("seat--selected");
        _selectedSuspect = players[seatIndex];

        var confirmBtn = _popupLayer?.Q<Button>("btn-confirm-arrest");
        if (confirmBtn != null) confirmBtn.SetEnabled(true);
    }

    private void ShowRevealResultPopup(bool didWin, PlayerData pickedTarget, RoleType target)
    {
        if (pickedTarget == null) return;

        ShowPopup(revealResultAsset, () =>
        {
            var statusLbl = _popupLayer.Q<Label>("lbl-result-status");
            if (statusLbl != null)
            {
                statusLbl.text = didWin
                    ? $"Police Caught the {target}!"
                    : $"Wrong Arrest! {pickedTarget.Name} was {pickedTarget.Role}.";
            }

            var nameLbl = _popupLayer.Q<Label>("lbl-revealed-name");
            if (nameLbl != null) nameLbl.text = pickedTarget.Name;

            var iconEl = _popupLayer.Q<VisualElement>("icon-revealed-role");
            SetRoleIconClass(iconEl, pickedTarget.Role);

            var roleNameLbl = _popupLayer.Q<Label>("lbl-revealed-role");
            if (roleNameLbl != null) roleNameLbl.text = pickedTarget.Role.ToString();

            var viewScoresBtn = _popupLayer.Q<Button>("btn-view-scores");
            if (viewScoresBtn != null)
                viewScoresBtn.clicked += () => GameStateManager.Instance.OnResultRevealComplete();
        });
    }

    private void SetRoleIconClass(VisualElement element, RoleType role)
    {
        if (element == null) return;
        foreach (var cls in RoleImageClasses) element.RemoveFromClassList(cls);
        element.AddToClassList("role-img-" + role.ToString().ToLower());
    }

    private void SetHiddenRoleIconClass(VisualElement element)
    {
        if (element == null) return;
        foreach (var cls in RoleImageClasses) element.RemoveFromClassList(cls);
        element.AddToClassList("role-img-hidden");
    }
}

using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;
using System.Collections.Generic;
using System.Linq;

[System.Serializable]
public class Move
{
    public int id;
    public string ename;
    public string cname;
    public string jname;
    public string type;
    public int power = -1; // Default to -1 if not present
    public int accuracy = -1; // Default to -1 if not present
    public int pp;
    public int tm = -1;
    public string category; // 物理 (Physical), 特殊 (Special), 变化 (Status)
    
    // For runtime tracking
    [System.NonSerialized]
    public int currentPP;
    
    // Helper properties
    public int? PowerNullable => power == -1 ? (int?)null : power;
    public int? AccuracyNullable => accuracy == -1 ? (int?)null : accuracy;
    
    // Helper property to get English category
    public string CategoryEnglish
    {
        get
        {
            if (category == "物理") return "Physical";
            if (category == "特殊") return "Special";
            if (category == "变化") return "Status";
            return category;
        }
    }
    
    // Helper property to check if it's an attacking move
    public bool IsAttackingMove
    {
        get
        {
            return power > 0 && (category == "物理" || category == "特殊");
        }
    }
}

[System.Serializable]
public class MoveList
{
    public List<Move> moves;
}

public class BattleController : MonoBehaviour
{
    [Header("Player Settings")]
    public GameObject player;
    public float playerMaxHP = 100f;
    public string playerType = "Electric"; // Set Pokemon type
    private float playerHP;
    private int playerAttackStage = 0; // -6 to +6
    private int playerDefenseStage = 0;
    private int playerSpeedStage = 0;
    
    [Header("Opponent Settings")]
    public GameObject opponent;
    public float opponentMaxHP = 100f;
    public string opponentType = "Water"; // Set Pokemon type
    private float opponentHP;
    private int opponentAttackStage = 0;
    private int opponentDefenseStage = 0;
    private int opponentSpeedStage = 0;
    
    [Header("Move Data")]
    public TextAsset movesJsonFile; // Drag your JSON file here in Inspector
    
    [Header("UI Elements - TextMeshPro")]
    public TextMeshProUGUI battleLogText;
    public TextMeshProUGUI playerHPText;
    public TextMeshProUGUI opponentHPText;
    public Button[] moveButtons = new Button[4];
    public TextMeshProUGUI[] moveButtonTexts = new TextMeshProUGUI[4];
    public GameObject moveSelectionPanel;
    public TextMeshProUGUI turnIndicatorText;
    public ScrollRect battleLogScrollRect;
    public TextMeshProUGUI playerStatsText;
    public TextMeshProUGUI opponentStatsText;
    
    [Header("Audio")]
    public AudioSource audioSource;
    public AudioClip attackSound;
    public AudioClip moveHitSound;
    public AudioClip moveMissSound;
    public AudioClip statUpSound;
    public AudioClip statDownSound;
    public AudioClip faintSound;
    public AudioClip victorySound;
    
    [Header("Scene Settings")]
    public string nextSceneName;
    
    [Header("Invisibility Settings")]
    public KeyCode invisibilityToggleKey = KeyCode.I;
    
    private Animator playerAnimator;
    private Animator opponentAnimator;
    private Renderer playerRenderer;
    private bool isInvisible = false;
    private bool battleEnded = false;
    private bool isPlayerTurn = true;
    private bool waitingForPlayerInput = true;
    
    // Movesets
    private List<Move> allMoves;
    private List<Move> playerMoves;
    private List<Move> opponentMoves;
    
    private float opponentThinkTime = 2f;
    private float thinkTimer = 0f;
    
    // Stat-changing move names (you can expand this list)
    private HashSet<string> attackLoweringMoves = new HashSet<string> 
    { "Growl", "Tail Whip", "Leer", "String Shot", "Scary Face", "Charm", "Feather Dance", "Fake Tears", "Parting Shot" };
    
    private HashSet<string> defenseLoweringMoves = new HashSet<string> 
    { "Leer", "Tail Whip", "Screech", "Acid", "Razor Shell", "Crunch", "Iron Tail", "Rock Smash", "Crush Claw" };
    
    private HashSet<string> speedLoweringMoves = new HashSet<string> 
    { "String Shot", "Scary Face", "Icy Wind", "Rock Tomb", "Bulldoze", "Low Sweep", "Electroweb", "Bubble Beam" };
    
    private HashSet<string> attackRaisingMoves = new HashSet<string> 
    { "Swords Dance", "Howl", "Meditate", "Sharpen", "Hone Claws", "Work Up", "Bulk Up", "Dragon Dance" };
    
    private HashSet<string> defenseRaisingMoves = new HashSet<string> 
    { "Harden", "Withdraw", "Defense Curl", "Barrier", "Iron Defense", "Acid Armor", "Cotton Guard", "Cosmic Power" };
    
    private HashSet<string> speedRaisingMoves = new HashSet<string> 
    { "Agility", "Rock Polish", "Autotomize", "Shift Gear", "Dragon Dance", "Quiver Dance", "Flame Charge" };

    void Start()
    {
        playerHP = playerMaxHP;
        opponentHP = opponentMaxHP;
        
        if (player != null)
        {
            playerAnimator = player.GetComponent<Animator>();
            playerRenderer = player.GetComponent<Renderer>();
        }
        
        if (opponent != null)
            opponentAnimator = opponent.GetComponent<Animator>();
        
        if (audioSource == null)
            audioSource = gameObject.AddComponent<AudioSource>();
        
        LoadMoveData();
        AssignPlayerMoves();
        AssignOpponentMoves();
        SetupMoveButtons();
        UpdateUI();
        UpdateStatsDisplay();
        AddBattleLog("=== Battle Start! ===");
        AddBattleLog("Player Type: " + playerType);
        AddBattleLog("Opponent Type: " + opponentType);
        AddBattleLog("");
        StartPlayerTurn();
    }

    void Update()
    {
        if (battleEnded)
            return;
        
        // Toggle invisibility
        if (Input.GetKeyDown(invisibilityToggleKey))
        {
            ToggleInvisibility();
        }
        
        // Handle opponent turn
        if (!isPlayerTurn && !waitingForPlayerInput)
        {
            thinkTimer += Time.deltaTime;
            if (thinkTimer >= opponentThinkTime)
            {
                OpponentChooseMove();
                thinkTimer = 0f;
            }
        }
    }

    void LoadMoveData()
    {
        if (movesJsonFile == null)
        {
            Debug.LogError("Moves JSON file not assigned! Please assign it in the Inspector.");
            return;
        }
        
        try
        {
            // The JSON is an array, so we need to wrap it
            string jsonText = movesJsonFile.text;
            
            // Wrap the array in an object for Unity's JsonUtility
            string wrappedJson = "{\"moves\":" + jsonText + "}";
            
            MoveList moveList = JsonUtility.FromJson<MoveList>(wrappedJson);
            allMoves = moveList.moves;
            
            // Initialize currentPP for all moves
            foreach (var move in allMoves)
            {
                move.currentPP = move.pp;
            }
            
            Debug.Log("Loaded " + allMoves.Count + " moves from JSON!");
            
            // Debug: Show available types
            var uniqueTypes = allMoves.Select(m => m.type).Distinct().OrderBy(t => t).ToList();
            Debug.Log("Available types in JSON: " + string.Join(", ", uniqueTypes));
            
            // Debug: Show attacking moves count
            var attackingMoves = allMoves.Where(m => m.IsAttackingMove).ToList();
            Debug.Log("Total attacking moves: " + attackingMoves.Count);
            
            // Debug: Show first few attacking moves
            Debug.Log("Example attacking moves:");
            foreach (var move in attackingMoves.Take(10))
            {
                Debug.Log($"  - {move.ename} (Type: {move.type}, Power: {move.power}, Category: {move.category})");
            }
            
            AddBattleLog("Loaded " + allMoves.Count + " moves!");
        }
        catch (System.Exception e)
        {
            Debug.LogError("Error loading moves JSON: " + e.Message);
            Debug.LogError("Stack trace: " + e.StackTrace);
            allMoves = new List<Move>();
        }
    }

    void AssignPlayerMoves()
    {
        playerMoves = new List<Move>();
        
        if (allMoves == null || allMoves.Count == 0)
        {
            Debug.LogError("No moves loaded!");
            return;
        }
        
        // Debug: Check if attacking moves exist
        var allAttackingMoves = allMoves.Where(m => m.IsAttackingMove).ToList();
        Debug.Log("Total attacking moves available: " + allAttackingMoves.Count);
        
        // Get attacking moves of player's type (物理 or 特殊 with power)
        var typeMoves = allMoves.Where(m => 
            m.type == playerType && 
            m.IsAttackingMove
        ).ToList();
        
        Debug.Log("Found " + typeMoves.Count + " " + playerType + " type attacking moves");
        
        // If not enough moves of that type, add Normal type attacking moves
        if (typeMoves.Count < 4)
        {
            var normalMoves = allMoves.Where(m => 
                m.type == "Normal" && 
                m.IsAttackingMove
            ).ToList();
            Debug.Log("Adding " + normalMoves.Count + " Normal type moves");
            typeMoves.AddRange(normalMoves);
        }
        
        // If still not enough, just get ANY attacking moves
        if (typeMoves.Count < 4)
        {
            Debug.LogWarning("Still not enough moves. Adding any attacking moves.");
            var anyAttackingMoves = allAttackingMoves.Where(m => !typeMoves.Contains(m)).ToList();
            typeMoves.AddRange(anyAttackingMoves);
        }
        
        // Randomly select 4 moves
        var random = new System.Random();
        var selectedMoves = typeMoves.OrderBy(x => random.Next()).Take(4).ToList();
        
        // Create copies so PP tracking works independently
        foreach (var move in selectedMoves)
        {
            playerMoves.Add(CopyMove(move));
        }
        
        // Make sure we have 4 moves (fallback to any attacking move)
        while (playerMoves.Count < 4 && allAttackingMoves.Count > 0)
        {
            var fallbackMove = allAttackingMoves[random.Next(allAttackingMoves.Count)];
            if (!playerMoves.Any(m => m.id == fallbackMove.id))
            {
                playerMoves.Add(CopyMove(fallbackMove));
            }
        }
        
        AddBattleLog("<color=#00FF00>Player Moves:</color>");
        foreach (var move in playerMoves)
        {
            AddBattleLog("  - " + move.ename + " (" + move.type + " - " + move.CategoryEnglish + ")");
        }
        AddBattleLog("");
    }

    void AssignOpponentMoves()
    {
        opponentMoves = new List<Move>();
        
        if (allMoves == null || allMoves.Count == 0)
        {
            Debug.LogError("No moves loaded!");
            return;
        }
        
        var allAttackingMoves = allMoves.Where(m => m.IsAttackingMove).ToList();
        
        // Get attacking moves of opponent's type (物理 or 特殊 with power)
        var typeMoves = allMoves.Where(m => 
            m.type == opponentType && 
            m.IsAttackingMove
        ).ToList();
        
        Debug.Log("Found " + typeMoves.Count + " " + opponentType + " type attacking moves");
        
        // If not enough moves of that type, add Normal type attacking moves
        if (typeMoves.Count < 4)
        {
            var normalMoves = allMoves.Where(m => 
                m.type == "Normal" && 
                m.IsAttackingMove
            ).ToList();
            typeMoves.AddRange(normalMoves);
        }
        
        // If still not enough, just get ANY attacking moves
        if (typeMoves.Count < 4)
        {
            var anyAttackingMoves = allAttackingMoves.Where(m => !typeMoves.Contains(m)).ToList();
            typeMoves.AddRange(anyAttackingMoves);
        }
        
        // Randomly select 4 moves
        var random = new System.Random();
        var selectedMoves = typeMoves.OrderBy(x => random.Next()).Take(4).ToList();
        
        // Create copies so PP tracking works independently
        foreach (var move in selectedMoves)
        {
            opponentMoves.Add(CopyMove(move));
        }
        
        // Make sure we have 4 moves (fallback to any attacking move)
        while (opponentMoves.Count < 4 && allAttackingMoves.Count > 0)
        {
            var fallbackMove = allAttackingMoves[random.Next(allAttackingMoves.Count)];
            if (!opponentMoves.Any(m => m.id == fallbackMove.id))
            {
                opponentMoves.Add(CopyMove(fallbackMove));
            }
        }
        
        AddBattleLog("<color=#FF0000>Opponent Moves:</color>");
        foreach (var move in opponentMoves)
        {
            AddBattleLog("  - " + move.ename + " (" + move.type + " - " + move.CategoryEnglish + ")");
        }
        AddBattleLog("");
    }

    Move CopyMove(Move original)
    {
        return new Move
        {
            id = original.id,
            ename = original.ename,
            cname = original.cname,
            jname = original.jname,
            type = original.type,
            power = original.power,
            accuracy = original.accuracy,
            pp = original.pp,
            tm = original.tm,
            category = original.category,
            currentPP = original.pp
        };
    }

    void SetupMoveButtons()
    {
        for (int i = 0; i < moveButtons.Length && i < playerMoves.Count; i++)
        {
            int moveIndex = i;
            moveButtons[i].onClick.RemoveAllListeners();
            moveButtons[i].onClick.AddListener(() => OnMoveButtonClicked(moveIndex));
            
            UpdateMoveButtonDisplay(i);
        }
    }

    void UpdateMoveButtonDisplay(int index)
    {
        if (index >= playerMoves.Count) return;
        
        Move move = playerMoves[index];
        string moveText = "<b>" + move.ename + "</b>";
        
        moveText += "\n<size=80%>";
        
        if (move.power > 0)
            moveText += "Power: " + move.power;
        else
            moveText += "Power: --";
            
        if (move.accuracy > 0)
            moveText += " | Acc: " + move.accuracy + "%";
        else
            moveText += " | Acc: --";
            
        moveText += "\nPP: " + move.currentPP + "/" + move.pp;
        moveText += " | " + move.CategoryEnglish;
        moveText += "\n<color=#FFAA00>" + move.type + "</color></size>";
        
        moveButtonTexts[index].text = moveText;
    }

    void OnMoveButtonClicked(int moveIndex)
    {
        if (!waitingForPlayerInput || !isPlayerTurn || battleEnded)
            return;
        
        if (playerMoves[moveIndex].currentPP <= 0)
        {
            AddBattleLog("No PP left for " + playerMoves[moveIndex].ename + "!");
            PlaySound(moveMissSound);
            return;
        }
        
        UseMove(playerMoves[moveIndex], true);
        waitingForPlayerInput = false;
        moveSelectionPanel.SetActive(false);
        
        if (!battleEnded)
        {
            Invoke("StartOpponentTurn", 1.5f);
        }
    }

    void UseMove(Move move, bool isPlayer)
    {
        string attacker = isPlayer ? "<color=#00FF00>Player</color>" : "<color=#FF0000>Opponent</color>";
        string defender = isPlayer ? "<color=#FF0000>Opponent</color>" : "<color=#00FF00>Player</color>";
        
        // Reduce PP
        move.currentPP--;
        
        // Play attack sound
        PlaySound(attackSound);
        
        // Animate
        if (isPlayer && playerAnimator != null)
            playerAnimator.SetTrigger("FastAttack");
        else if (!isPlayer && opponentAnimator != null)
            opponentAnimator.SetTrigger("FastAttack");
        
        AddBattleLog(attacker + " used <b>" + move.ename + "</b>!");
        
        // Check for stat-changing moves
        CheckStatChanges(move, isPlayer);
        
        // Check if move hits
        bool hits = true;
        if (move.accuracy > 0)
        {
            int roll = Random.Range(1, 101);
            hits = roll <= move.accuracy;
        }
        
        if (!hits)
        {
            AddBattleLog("  <color=#FFFF00>But it missed!</color>");
            PlaySound(moveMissSound);
            UpdateUI();
            return;
        }
        
        // Play hit sound
        PlaySound(moveHitSound);
        
        // Calculate damage
        if (move.power > 0)
        {
            float baseDamage = move.power;
            
            // Apply stat stage modifiers
            float attackModifier = 1.0f;
            float defenseModifier = 1.0f;
            
            // Use Attack stat for Physical (物理) moves, Special stat treated same for simplicity
            if (isPlayer)
            {
                attackModifier = GetStatModifier(playerAttackStage);
                defenseModifier = GetStatModifier(opponentDefenseStage);
            }
            else
            {
                attackModifier = GetStatModifier(opponentAttackStage);
                defenseModifier = GetStatModifier(playerDefenseStage);
            }
            
            float damage = baseDamage * attackModifier / defenseModifier;
            
            // Apply invisibility modifier
            if (!isPlayer && isInvisible)
            {
                damage = 0;
                AddBattleLog("  <color=#FFFF00>Player is invisible! The attack had no effect!</color>");
            }
            else
            {
                // Deal damage
                if (isPlayer)
                {
                    opponentHP -= damage;
                    opponentHP = Mathf.Max(0, opponentHP);
                }
                else
                {
                    playerHP -= damage;
                    playerHP = Mathf.Max(0, playerHP);
                }
                AddBattleLog("  " + defender + " took <color=#FF6666>" + damage.ToString("F0") + " damage!</color>");
            }
        }
        
        UpdateUI();
        UpdateStatsDisplay();
        CheckBattleEnd();
    }

    void CheckStatChanges(Move move, bool isPlayer)
    {
        string moveName = move.ename;
        
        // Check if move lowers opponent's stats
        if (attackLoweringMoves.Contains(moveName))
        {
            if (isPlayer)
                opponentAttackStage = LowerStat(opponentAttackStage, "Attack", false);
            else
                playerAttackStage = LowerStat(playerAttackStage, "Attack", true);
        }
        
        if (defenseLoweringMoves.Contains(moveName))
        {
            if (isPlayer)
                opponentDefenseStage = LowerStat(opponentDefenseStage, "Defense", false);
            else
                playerDefenseStage = LowerStat(playerDefenseStage, "Defense", true);
        }
        
        if (speedLoweringMoves.Contains(moveName))
        {
            if (isPlayer)
                opponentSpeedStage = LowerStat(opponentSpeedStage, "Speed", false);
            else
                playerSpeedStage = LowerStat(playerSpeedStage, "Speed", true);
        }
        
        // Check if move raises user's stats
        if (attackRaisingMoves.Contains(moveName))
        {
            if (isPlayer)
                playerAttackStage = RaiseStat(playerAttackStage, "Attack", true);
            else
                opponentAttackStage = RaiseStat(opponentAttackStage, "Attack", false);
        }
        
        if (defenseRaisingMoves.Contains(moveName))
        {
            if (isPlayer)
                playerDefenseStage = RaiseStat(playerDefenseStage, "Defense", true);
            else
                opponentDefenseStage = RaiseStat(opponentDefenseStage, "Defense", false);
        }
        
        if (speedRaisingMoves.Contains(moveName))
        {
            if (isPlayer)
                playerSpeedStage = RaiseStat(playerSpeedStage, "Speed", true);
            else
                opponentSpeedStage = RaiseStat(opponentSpeedStage, "Speed", false);
        }
    }

    int RaiseStat(int statStage, string statName, bool isPlayer)
    {
        if (statStage >= 6)
        {
            AddBattleLog("  " + (isPlayer ? "Player's" : "Opponent's") + " " + statName + " won't go any higher!");
            return statStage;
        }
        
        statStage++;
        PlaySound(statUpSound);
        AddBattleLog("  <color=#00FF00>" + (isPlayer ? "Player's" : "Opponent's") + " " + statName + " rose!</color>");
        
        return statStage;
    }

    int LowerStat(int statStage, string statName, bool isPlayer)
    {
        if (statStage <= -6)
        {
            AddBattleLog("  " + (isPlayer ? "Player's" : "Opponent's") + " " + statName + " won't go any lower!");
            return statStage;
        }
        
        statStage--;
        PlaySound(statDownSound);
        AddBattleLog("  <color=#FF6666>" + (isPlayer ? "Player's" : "Opponent's") + " " + statName + " fell!</color>");
        
        return statStage;
    }

    float GetStatModifier(int stage)
    {
        // Pokemon stat stage multipliers
        switch (stage)
        {
            case -6: return 0.25f;
            case -5: return 0.28f;
            case -4: return 0.33f;
            case -3: return 0.40f;
            case -2: return 0.50f;
            case -1: return 0.66f;
            case 0: return 1.0f;
            case 1: return 1.5f;
            case 2: return 2.0f;
            case 3: return 2.5f;
            case 4: return 3.0f;
            case 5: return 3.5f;
            case 6: return 4.0f;
            default: return 1.0f;
        }
    }

    void UpdateStatsDisplay()
    {
        if (playerStatsText != null)
        {
            string stats = "<b>Player Stats</b>\n";
            stats += "ATK: " + GetStatStageString(playerAttackStage) + "\n";
            stats += "DEF: " + GetStatStageString(playerDefenseStage) + "\n";
            stats += "SPD: " + GetStatStageString(playerSpeedStage);
            playerStatsText.text = stats;
        }
        
        if (opponentStatsText != null)
        {
            string stats = "<b>Opponent Stats</b>\n";
            stats += "ATK: " + GetStatStageString(opponentAttackStage) + "\n";
            stats += "DEF: " + GetStatStageString(opponentDefenseStage) + "\n";
            stats += "SPD: " + GetStatStageString(opponentSpeedStage);
            opponentStatsText.text = stats;
        }
    }

    string GetStatStageString(int stage)
    {
        if (stage > 0)
            return "<color=#00FF00>+" + stage + "</color>";
        else if (stage < 0)
            return "<color=#FF6666>" + stage + "</color>";
        else
            return "0";
    }

    void OpponentChooseMove()
    {
        // Choose a random move with PP
        var availableMoves = opponentMoves.Where(m => m.currentPP > 0).ToList();
        
        if (availableMoves.Count == 0)
        {
            AddBattleLog("Opponent has no moves left!");
            EndBattle(true);
            return;
        }
        
        Move chosenMove = availableMoves[Random.Range(0, availableMoves.Count)];
        UseMove(chosenMove, false);
        
        if (!battleEnded)
        {
            Invoke("StartPlayerTurn", 1.5f);
        }
    }

    void StartPlayerTurn()
    {
        isPlayerTurn = true;
        waitingForPlayerInput = true;
        moveSelectionPanel.SetActive(true);
        turnIndicatorText.text = "Your Turn!";
        turnIndicatorText.color = Color.green;
        UpdateMoveButtons();
        AddBattleLog("<color=#00FFFF>--- Your Turn ---</color>");
    }

    void StartOpponentTurn()
    {
        isPlayerTurn = false;
        waitingForPlayerInput = false;
        turnIndicatorText.text = "Opponent's Turn...";
        turnIndicatorText.color = Color.red;
        AddBattleLog("<color=#FFAA00>--- Opponent's Turn ---</color>");
        thinkTimer = 0f;
    }

    void UpdateMoveButtons()
    {
        for (int i = 0; i < moveButtons.Length && i < playerMoves.Count; i++)
        {
            UpdateMoveButtonDisplay(i);
            moveButtons[i].interactable = playerMoves[i].currentPP > 0;
        }
    }

    void UpdateUI()
    {
        if (playerHPText != null)
            playerHPText.text = "<b>Player HP:</b> " + playerHP.ToString("F0") + "/" + playerMaxHP.ToString("F0");
        
        if (opponentHPText != null)
            opponentHPText.text = "<b>Opponent HP:</b> " + opponentHP.ToString("F0") + "/" + opponentMaxHP.ToString("F0");
        
        if (isPlayerTurn)
            UpdateMoveButtons();
    }

    void AddBattleLog(string message)
    {
        if (battleLogText != null)
        {
            battleLogText.text += message + "\n";
            
            // Auto-scroll to bottom
            if (battleLogScrollRect != null)
            {
                Canvas.ForceUpdateCanvases();
                battleLogScrollRect.verticalNormalizedPosition = 0f;
            }
        }
        Debug.Log(message);
    }

    void CheckBattleEnd()
    {
        if (playerHP <= 0)
        {
            PlaySound(faintSound);
            EndBattle(false);
        }
        else if (opponentHP <= 0)
        {
            PlaySound(faintSound);
            EndBattle(true);
        }
    }

    void EndBattle(bool playerWon)
    {
        battleEnded = true;
        moveSelectionPanel.SetActive(false);
        
        if (playerWon)
        {
            PlaySound(victorySound);
            AddBattleLog("");
            AddBattleLog("<color=#FFFF00>=================</color>");
            AddBattleLog("<size=150%><color=#FFFF00>YOU WON THE BATTLE!</color></size>");
            AddBattleLog("<color=#FFFF00>=================</color>");
            turnIndicatorText.text = "Victory!";
            turnIndicatorText.color = Color.yellow;
            Invoke("LoadNextScene", 3f);
        }
        else
        {
            AddBattleLog("");
            AddBattleLog("<color=#FF0000>=================</color>");
            AddBattleLog("<size=150%><color=#FF0000>YOU LOST THE BATTLE!</color></size>");
            AddBattleLog("<color=#FF0000>=================</color>");
            turnIndicatorText.text = "Defeat...";
            turnIndicatorText.color = Color.red;
        }
    }

    void ToggleInvisibility()
    {
        isInvisible = !isInvisible;
        
        if (playerRenderer != null)
        {
            playerRenderer.enabled = !isInvisible;
        }
        
        AddBattleLog("<color=#FFFF00>>> Invisibility: " + (isInvisible ? "ON" : "OFF") + " <<</color>");
    }

    void PlaySound(AudioClip clip)
    {
        if (audioSource != null && clip != null)
        {
            audioSource.PlayOneShot(clip);
        }
    }

    void LoadNextScene()
    {
        if (!string.IsNullOrEmpty(nextSceneName))
        {
            Debug.Log("Loading scene: " + nextSceneName);
            SceneManager.LoadScene(nextSceneName);
        }
        else
        {
            Debug.LogWarning("Next scene name is not set!");
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class gameManager : MonoBehaviour
{
    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    private static void logDiagnostic(string message) { Debug.Log(message); }

    public static gameManager instance { get; private set; }

    [Header("References")]
    public frequencyManager frequencyManager;
    public playerController playerController;
    [UnityEngine.Serialization.FormerlySerializedAs("OverlayObj")]
    public GameObject overlayObj;
    public GameObject starfieldEffect;
    public GameObject mothership;
    public toneCloudPlayer toneCloud;   // assign in Inspector
    public float cloudDuration = 2f;    // how long the cloud plays between loops
    [Header("Study instructions")]
    [Tooltip("Show the assigned reminder after every N completed gameplay trials. Applies to the next run; tutorial trials are excluded.")]
    [Min(1)] public int instructionReminderInterval = 1;
    //public auraHud auraHud;
    //auraHud hud = FindObjectOfType<auraHud>();

    // --- Aura tuning constants ---
    private const float predictionAuraBase = 300f;
    private const float cometDestroyAuraBase = 50f;
    private const float auraRewardWindow = 3f;
    private const float wrongPredictionPenalty = 50f;
    private const float cometHitPenalty = 100f;


    // --- Public read-only state ---
    [UnityEngine.Serialization.FormerlySerializedAs("CurrentHealth")]
    public float currentHealth;
    public float aura { get; private set; }
    public int consecutiveCorrectPredictions { get; private set; }
    public bool isGameActive { get; private set; }
    public GameObject activeComet { get; private set; }
    public bool isPractice => gameObject.scene.name == cloudAccount.tutorialScene;
    public bool practiceInputEnabled { get; set; }
    public event Action<int> onPredictionMiss;
    public event Action<GameObject> onCometCreated;
    public event Action onRecovery;
    public event Action onPracticeRestart;

    // --- Second-guess tracking ---
    public bool isSecondGuessWindow { get; private set; }
    private int secondGuessQuadrant = -1;
    private bool secondGuessRecorded = false;
    private bool predictionPenaltyApplied;

    // --- Events for other systems (comet spawner, UI, effects) ---
    public event Action<int> onCometSpawn;            // passes quadrant index
    public event Action<int> onPredictionSuccess;     // passes quadrant index
    public event Action onHealthChanged;
    public event Action<float> onAuraChanged;
    public event Action<float> onXpChanged;
    public event Action onGameStarted;
    public event Action<gameSessionData> onGameOver;
    public event Action onLevelAdvanced;
    public event Action<int> onRoundStart;            // passes quadrant index

    // --- Internal round state ---
    public enum roundStateType { prediction, cometActive, resolved }  // state manager
    public roundStateType roundState;

    private List<int> recentQuadrants = new List<int>();
    private int currentQuadrant;
    private int predictedQuadrant;
    private float roundStartTime;
    private int roundIndex;
    private float cometSpawnTime;
    //private float predictionDecisionTime = -1f;
    private float predictionClickTime = -1f;

    private gameSessionData sessionData;
    public researchRecorder research { get; private set; }
    public string runEndReason { get; private set; }
    private bool audioStartPending;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
    }


    private void Start()
    {
        
    }

    private void Update()
    {
        checkHealth();
    }

    //kick off the game
    public void startGame()
    {
        if (isPractice) return;
        if (audioStartPending || isGameActive || cloudAccount.instance == null || cloudAccount.instance.busy) return;
        audioStartPending = true;
        StartCoroutine(startAfterAudioLoads());
    }

    private IEnumerator startAfterAudioLoads()
    {
        yield return frequencyManager.waitForRecordings();
        if (isGameActive || cloudAccount.instance == null || cloudAccount.instance.busy || !frequencyManager.tryPrepareLoudness())
        { audioStartPending = false; yield break; }
        var account = cloudAccount.instance;
        if (account.signedIn && account.consentComplete && account.tutorialComplete)
            yield return studyInstructions.prepareRun(this);
        audioStartPending = false;
        var launch = FindFirstObjectByType<launchSequence>();
        if (launch != null && account.signedIn && account.consentComplete && account.tutorialComplete)
            launch.requestLaunch(account.requestStart, beginGame);
        else
            account.requestStart(beginGame);
    }

    private void beginGame()
    {
        if (isGameActive) return;
        if (!frequencyManager.tryPrepareLoudness()) return;

        Time.timeScale = 1f;
        var settings = gameSettings.instance;
        // Clamp before the first trial and checkpoint, including stale settings.
        settings.level = Mathf.Clamp(settings.level, 0, gameSettings.maxLevelIndex);
        currentHealth = settings.maxHealth;
        //healthBar.instance.initialize(currentHealth);

        healthBar.instance.initialize(settings.maxHealth);

        consecutiveCorrectPredictions = 0;
        roundIndex = 0;
        recentQuadrants.Clear();
        aura = 0f;
        isGameActive = true;
        overlayObj.SetActive(false);
        starfieldEffect.SetActive(true);

        sessionData = new gameSessionData
        {
            playerName = settings.playerName,
            sessionId = cloudAccount.instance.activeSessionId,
            sessionStartTimestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            results = new List<sequenceResult>()
        };

        runEndReason=null;
        if(cloudAccount.instance.canRecordResearch) {
            if(research==null)research=gameObject.AddComponent<researchRecorder>();
            research.initialize(this);
        }
        cloudAccount.instance.gameplayStarted(sessionData.sessionStartTimestamp);

        logDiagnostic($"[gameManager] Game started �� Player: {settings.playerName}, Level: {settings.level}");
        onGameStarted?.Invoke();
        StartCoroutine(gameLoop());
    }

    // ------------------------------------------------------------------
    //  Core game loop
    // ------------------------------------------------------------------
    private IEnumerator gameLoop()
    {
        while (currentHealth > 0)
        {
            if (!frequencyManager.tryPrepareLoudness())
            {
                endGame();
                yield break;
            }
            var preset = gameSettings.instance.getCurrentPreset();

            // 1 �� Pick a quadrant (no 3+ identical in a row)
            currentQuadrant = pickQuadrant();
            recentQuadrants.Add(currentQuadrant);
            if (recentQuadrants.Count > 2)
                recentQuadrants.RemoveAt(0);

            // 2 �� Reset round
            roundState = roundStateType.prediction;
            predictedQuadrant = -1;
            roundStartTime = Time.time;
            predictionClickTime = -1f;
            cometSpawnTime = -1f;
            isSecondGuessWindow = false;
            secondGuessQuadrant = -1;
            secondGuessRecorded = false;
            predictionPenaltyApplied = false;


            logDiagnostic($"[Round {roundIndex + 1}] Q{currentQuadrant + 1} | Level {gameSettings.instance.level}");
            onRoundStart?.Invoke(currentQuadrant);

            research?.beginTrial(roundIndex,currentQuadrant);

            // 3 �� Play note sequence
            frequencyManager.playNoteSequence(currentQuadrant);

            // 4 �� Prediction window = sequence length + preSpawnDelay
            //float sequenceDuration = preset.notesPerSequence
            //                         * (preset.noteDuration + preset.pauseBetweenNotes);
            //float predictionWindow = sequenceDuration + preset.preSpawnDelay;

            float predictionWindow = preset.predictionWindow;

            float elapsed = 0f;
            while (elapsed < predictionWindow && roundState == roundStateType.prediction)
            {
                elapsed += Time.deltaTime;
                yield return null;  // �� pauses here, waits one frame, then loops again
            }

            // Correct prediction already resolved the round
            if (roundState == roundStateType.resolved)
            {
                frequencyManager.stopSequence();

                toneCloud.playToneCloud(cloudDuration);
                yield return new WaitForSeconds(cloudDuration + preset.pauseBetweenRounds);

                roundIndex++;
                yield return remindBetweenTrials();
                continue;
            }

            // 5 �� No (correct) prediction �� spawn comet
            if (roundState == roundStateType.prediction)
            {
                // Timed out with no input at all
                roundState = roundStateType.cometActive;
                applyPredictionPenalty();
                //frequencyManager.stopSequence();
                consecutiveCorrectPredictions = 0;  
                updateXpProgress(); //�� reset bar when player didn't even try
                logDiagnostic($"[Round {roundIndex + 1}] No prediction �� spawning comet");
                spawnComet(currentQuadrant);
                //onCometSpawn?.Invoke(currentQuadrant);
            }
            // If roundState is already cometActive, a wrong prediction triggered the spawn



            while (roundState == roundStateType.cometActive)
            {
                yield return null;
            }

            if (currentHealth <= 0)
            {
                yield break;
            }

            toneCloud.playToneCloud(cloudDuration);
            yield return new WaitForSeconds(cloudDuration + preset.pauseBetweenRounds);
            roundIndex++;
            yield return remindBetweenTrials();
        }
    }

    private IEnumerator remindBetweenTrials()
    {
        // The tone cloud has finished and the next trial's clock has not started.
        if (!isPractice && isGameActive && currentHealth > 0 &&
            studyInstructions.reminderDue(roundIndex, cloudAccount.instance.activeInstructionReminderInterval))
            yield return studyInstructions.showReminder(this);
    }

    // ------------------------------------------------------------------
    //  Player input hooks
    // ------------------------------------------------------------------


    // The player picks a quadrant before the comet spawns.
    // Called extenally
    public void onPlayerPrediction(int quadrant)
    {
        if (!isGameActive || Time.timeScale <= 0 || roundState != roundStateType.prediction) return;

        float decisionTime = Time.time - roundStartTime;
        predictedQuadrant = quadrant;
        research?.prediction(quadrant);

        if (quadrant == currentQuadrant) //correct
        {
            predictionClickTime = decisionTime;
            recordResult(sequenceOutcome.predicted, predictionClickTime, decisionTime); //log time
            consecutiveCorrectPredictions++;
            roundState = roundStateType.resolved;


            // First predictions earn 150-300 Aura, measured from round start.
            float auraGain = calculateAuraReward(predictionAuraBase, decisionTime);
            aura += auraGain;
            onAuraChanged?.Invoke(auraGain);
            logDiagnostic($"[Aura] Correct prediction in {decisionTime:F2}s �� +{auraGain:F0} | Aura: {aura:F0}");

            updateXpProgress();

            playerController.fancyShot();

            logDiagnostic($"[Round {roundIndex + 1}] CORRECT prediction Q{quadrant + 1} " +
                      $"in {decisionTime:F2}s �� Streak: {consecutiveCorrectPredictions}");
            onPredictionSuccess?.Invoke(currentQuadrant);
            if (!isPractice) checkLevelAdvancement();
        }
        else //incorrect
        {
            predictionClickTime = decisionTime;
            consecutiveCorrectPredictions = 0;
            roundState = roundStateType.cometActive;

            playerController.failedPredictionShot();
            applyPredictionPenalty();
            //frequencyManager.stopSequence();

            updateXpProgress();

            logDiagnostic($"[Round {roundIndex + 1}] WRONG �� guessed Q{quadrant + 1}, " +
                      $"actual Q{currentQuadrant + 1} �� spawning comet");


            onPredictionMiss?.Invoke(quadrant);
            StartCoroutine(delayedSpawnComet(currentQuadrant));
        }
    }



    // Only the beam contacting this round's live comet may award a recovery.
    public void interceptComet(GameObject comet)
    {
        if (!isGameActive || Time.timeScale <= 0 || roundState != roundStateType.cometActive) return;
        if (comet == null || comet != activeComet || !comet.activeInHierarchy) return;

        activeComet = null;
        comet.GetComponent<radioactiveDamage>()?.stopDamage();
        comet.SetActive(false);
        Destroy(comet);
        onCometDestroyedByPlayer();
    }

    /// The player destroyed the comet with the charging beam.
    public void onCometDestroyedByPlayer()
    {
        if (roundState != roundStateType.cometActive) return;

        float resolvedTime = Time.time - roundStartTime;
        recordResult(sequenceOutcome.destroyed, predictionClickTime, resolvedTime); //log time

        frequencyManager.stopSequence(); //stops the sequence


        // Backup interceptions earn 25-50 Aura for limiting comet exposure.
        // A beam charged before spawn can earn the maximum, never more.
        float cometReactionTime = Time.time - cometSpawnTime;
        float auraGain = calculateAuraReward(cometDestroyAuraBase, cometReactionTime);
        aura += auraGain;
        onAuraChanged?.Invoke(auraGain);
        logDiagnostic($"[Aura] Comet destroyed in {cometReactionTime:F2}s �� +{auraGain:F0} | Aura: {aura:F0}");



        consecutiveCorrectPredictions = 0;
        roundState = roundStateType.resolved; //change state
        onRecovery?.Invoke();

        logDiagnostic($"[Round {roundIndex + 1}] Comet destroyed (backup) in {resolvedTime:F2}s");
    }


    public void onCometHitShip()
    {
        if (roundState != roundStateType.cometActive) return;

        float resolvedTime = Time.time - roundStartTime;
        recordResult(sequenceOutcome.hit, predictionClickTime, resolvedTime); //log time
        consecutiveCorrectPredictions = 0;
        currentHealth -= 100;

        // --- Aura: big fixed penalty ---
        aura -= cometHitPenalty;
        onAuraChanged?.Invoke(-cometHitPenalty);
        logDiagnostic($"[Aura] Comet hit ship �� -{cometHitPenalty} | Aura: {aura:F0}");

        roundState = roundStateType.resolved; //change state


        logDiagnostic($"[Round {roundIndex + 1}] COMET HIT �� Health: {currentHealth}/{gameSettings.instance.maxHealth}");
        onHealthChanged?.Invoke();

        if (currentHealth <= 0)
        {
            runEndReason="impact";
            frequencyManager.stopSequence();
            endGame();
        }
    }

    private void applyPredictionPenalty()
    {
        // A wrong answer and an unanswered round cost the same, once per round.
        // A timeout keeps its absent prediction; do not invent a research response.
        if (predictionPenaltyApplied || predictedQuadrant == currentQuadrant) return;
        predictionPenaltyApplied=true;
        aura -= wrongPredictionPenalty;
        onAuraChanged?.Invoke(-wrongPredictionPenalty);
        string reason = predictedQuadrant < 0 ? "Prediction timed out" : "Wrong prediction";
        logDiagnostic($"[Aura] {reason}: -{wrongPredictionPenalty} | Aura: {aura:F0}");
    }

    private static float calculateAuraReward(float baseReward, float reactionTime)
    {
        // Start at the base reward, then decrease to half over three seconds.
        // Clamping keeps instant interceptions and long delays within that range.
        float elapsed = Mathf.Clamp01(reactionTime / auraRewardWindow);
        return Mathf.Lerp(baseReward, baseReward * .5f, elapsed);
    }


    // ------------------------------------------------------------------
    //  Internals
    // ------------------------------------------------------------------

    private int pickQuadrant()
    {
        int picked;
        int attempts = 0;

        do
        {
            picked = UnityEngine.Random.Range(0, 4);
            attempts++;
        }
        while (recentQuadrants.Count >= 2
               && recentQuadrants[recentQuadrants.Count - 1] == picked
               && recentQuadrants[recentQuadrants.Count - 2] == picked
               && attempts < 20);

        return picked;
    }


    //private IEnumerator delayedSpawnComet(int quadrant) //after player misses
    //{
    //    yield return new WaitForSeconds(gameSettings.instance.cometSpawnDelay); //in this delay, we check if players make meaningful second guesses
    //    spawnComet(quadrant); //comet spawns
    //}

    private IEnumerator delayedSpawnComet(int quadrant)
    {
        // Open the second-guess window
        isSecondGuessWindow = true;
        secondGuessQuadrant = -1;
        secondGuessRecorded = false;

        yield return new WaitForSeconds(isPractice ? .7f : gameSettings.instance.getCurrentPreset().cometSpawnDelay);

        // Close the window
        isSecondGuessWindow = false;

        spawnComet(quadrant);
    }


    public void onSecondGuess(int quadrant)
    {
        if (!isGameActive || Time.timeScale <= 0 || !isSecondGuessWindow || predictedQuadrant < 0 || quadrant < 0 || quadrant > 3) return;

        if (secondGuessRecorded)
        {
            // Preserve the first choice, but identify later changes before reveal.
            // A lane sweep must not look like a single committed research response.
            if (quadrant != secondGuessQuadrant) research?.reviseSecondGuess();
            return;
        }
        if (quadrant == predictedQuadrant) return;

        secondGuessQuadrant = quadrant;
        secondGuessRecorded = true;
        research?.secondGuess(quadrant);

        bool correct = (quadrant == currentQuadrant);

        logDiagnostic($"[Round {roundIndex + 1}] Second guess: Q{quadrant + 1} �� " +
                  $"{(correct ? "CORRECT" : "WRONG")} (actual Q{currentQuadrant + 1})");

        // The existing result and research recorder retain the original prediction.
    }


    // Ship and targets share the current viewport, including after a window resize.
    public float getLaneX(int quadrant)
    {
        var camera = Camera.main;
        float unitWidth = camera.orthographicSize * 2 * camera.aspect / 8;
        return unitWidth * (-3 + quadrant * 2);
    }

    private void spawnComet(int quadrant)
    {
        playerController.setHasPredictedThisRound(true); //the first ammo after appearing is the regular

        cometSpawnTime = Time.time; //log down comet spawning time for scoring

        float x = getLaneX(quadrant);

        Vector3 spawnPos = new Vector3(x, gameSettings.instance.cometSpawnY, 0f);
        var cometInstance = Instantiate(gameSettings.instance.cometPrefabs[quadrant], spawnPos, Quaternion.identity);
        cometInstance.GetComponent<cometBehavior>().quadrant = quadrant;
        activeComet = cometInstance;
        research?.spawned();

        var radioDamage = cometInstance.GetComponent<radioactiveDamage>();
        if (radioDamage != null)
        {
            if (!isPractice) radioDamage.initialize(mothership.transform); // pass the mothership, not the player
        }
        onCometCreated?.Invoke(cometInstance);
        onCometSpawn?.Invoke(quadrant);
    }

    private void recordResult(sequenceOutcome outcome, float predictionTime, float resolvedTime)
    {
        if (isPractice) return;
        var result = new sequenceResult
        {
            roundIndex = this.roundIndex,
            correctQuadrant = currentQuadrant,
            predictedQuadrant = predictedQuadrant,
            secondGuessQuadrant = this.secondGuessQuadrant,
            level = gameSettings.instance.level,
            predictionTime = predictionTime,   // CHANGED �� was decisionTime
            resolvedTime = resolvedTime,       // ADDED
            // Keep saved session labels compatible with existing records.
            outcome = outcome switch
            {
                sequenceOutcome.predicted => "Predicted",
                sequenceOutcome.destroyed => "Destroyed",
                sequenceOutcome.hit => "Hit",
                _ => outcome.ToString()
            },
            audioLoudness = frequencyManager.createLoudnessRecord(),
            timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        };

        sessionData.results.Add(result);
        research?.finish(result.outcome);

        string predLabel = result.predictedQuadrant >= 0
            ? $"Q{result.predictedQuadrant + 1}"
            : "None";

        logDiagnostic($"[Data] Round {result.roundIndex + 1} | " +
                  $"Correct: Q{result.correctQuadrant + 1} | " +
                  $"Predicted: {predLabel} | " +
                  $"Level: {result.level} | " +
                  $"Outcome: {result.outcome} | " +
                  $"PredTime: {result.predictionTime:F2}s | " +
                  $"ResolvedTime: {result.resolvedTime:F2}s");
    }

    //advance level
    private void checkLevelAdvancement()
    {
        // Keep playing and earning Aura at Level 4 without creating a Level 5 trial.
        if (gameSettings.instance.level >= gameSettings.maxLevelIndex) return;

        if (!gameSettings.instance.isCustomMode) { //only advance if not in custom mode
            var preset = gameSettings.instance.getCurrentPreset();

            if (consecutiveCorrectPredictions >= preset.consecutiveCorrectToAdvance)
            {
                gameSettings.instance.level++;
                consecutiveCorrectPredictions = 0;
                logDiagnostic($"[gameManager] LEVEL UP �� {gameSettings.instance.level}");
                onLevelAdvanced?.Invoke();
                onXpChanged?.Invoke(0f);
            }
        }
    }
    //update progress
    private void updateXpProgress()
    {
        logDiagnostic($"[XP] updateXpProgress called. isCustomMode={gameSettings.instance.isCustomMode}");

        if (gameSettings.instance.isCustomMode) return;

        var preset = gameSettings.instance.getCurrentPreset();
        float progress = (float)consecutiveCorrectPredictions / preset.consecutiveCorrectToAdvance;
        logDiagnostic($"[XP] Streak: {consecutiveCorrectPredictions}/{preset.consecutiveCorrectToAdvance} = {progress:F2}");
        onXpChanged?.Invoke(Mathf.Clamp01(progress));
    }

    private void stopRoundActivity()
    {
        StopAllCoroutines();
        studyInstructions.close(this);
        playerController.clearHeldInput(false);

        if (frequencyManager != null)
        {
            // Stop any note fades as well as the sequence itself.
            frequencyManager.StopAllCoroutines();
            frequencyManager.stopSequence();
        }

        if (toneCloud != null)
            toneCloud.stopCloud();
    }

    private void checkHealth()
    {
        if (isGameActive && currentHealth <= 0)
            endGame();
    }

    private void endGame()
    {
        if (!isGameActive) return;

        runEndReason=runEndReason??(currentHealth<=0?"radiationDeath":"audioUnavailable");
        research?.finish(runEndReason=="radiationDeath"?"RadiationDeath":"Interrupted",runEndReason=="audioUnavailable"?runEndReason:null);

        isGameActive = false;
        isSecondGuessWindow = false;
        roundState = roundStateType.resolved;
        stopRoundActivity();
        Time.timeScale = 0f;
        sessionData.finalLevel = gameSettings.instance.level + 1;
        sessionData.totalRounds = sessionData.results.Count;
        starfieldEffect.SetActive(false);

        int predicted = 0, destroyed = 0, hit = 0;
        int secondGuessAttempts = 0, secondGuessCorrect = 0;

        foreach (var r in sessionData.results)
        {
            if (r.outcome == "Predicted") predicted++;
            else if (r.outcome == "Destroyed") destroyed++;
            else if (r.outcome == "Hit") hit++;

            // TODO: check r.secondGuessQuadrant or however you store it
            // A value of -1 means no second guess was made
            if (r.secondGuessQuadrant >= 0)
            {
                secondGuessAttempts++;
                if (r.secondGuessQuadrant == r.correctQuadrant) secondGuessCorrect++;
            }
        }

        sessionData.totalPredictions = predicted;
        sessionData.totalDestroys = destroyed;
        sessionData.totalHits = hit;

        float secondGuessRate = secondGuessAttempts > 0
            ? (float)secondGuessCorrect / secondGuessAttempts * 100f
            : 0f;

        sessionData.secondGuessSuccessRate = secondGuessRate;

        logDiagnostic("=== GAME OVER ===");
        logDiagnostic($"Player: {sessionData.playerName} | Final Level: {sessionData.finalLevel}");
        logDiagnostic($"Rounds: {sessionData.totalRounds} | " +
                  $"Predicted: {predicted} | Destroyed: {destroyed} | Hit: {hit}");
        logDiagnostic($"Second Guesses: {secondGuessCorrect}/{secondGuessAttempts} ({secondGuessRate:F1}%)");

        onGameOver?.Invoke(sessionData);
    }

    public void restartGame()
    {
        if (isPractice) { onPracticeRestart?.Invoke(); return; }
        if (!frequencyManager.tryPrepareLoudness()) return;
        stopRoundActivity();

        // Deactivate old hazards before deferred destruction so they cannot
        // damage the new session or resolve its first round.
        foreach (var go in GameObject.FindGameObjectsWithTag("Comet"))
        {
            go.SetActive(false);
            Destroy(go);
        }
        activeComet = null;
        // --- Reset gameSettings level ---
        if (!gameSettings.instance.isCustomMode)
            gameSettings.instance.level = 0;

        // --- Reset all internal state ---
        currentHealth = gameSettings.instance.maxHealth;
        //healthBar.instance.initialize(currentHealth);
        aura = 0f;
        consecutiveCorrectPredictions = 0;
        roundIndex = 0;
        roundState = roundStateType.prediction;
        predictedQuadrant = -1;
        predictionClickTime = -1f;
        cometSpawnTime = -1f;
        recentQuadrants.Clear();
        isGameActive = false;
        isSecondGuessWindow = false;
        secondGuessQuadrant = -1;
        secondGuessRecorded = false;
        predictionPenaltyApplied = false;

        // --- Notify UI to reset ---
        onHealthChanged?.Invoke();
        onAuraChanged?.Invoke(0f);       // delta 0, HUD reads aura (which is 0)
        onXpChanged?.Invoke(0f);         // bar to 0
        onLevelAdvanced?.Invoke();       // HUD refreshes level display

        // --- Go ---
        startGame();
    }


    //getter & setter
    public float getCurrentHealth()
    {
        return currentHealth;
    }
    public void setCurrentHealth(int newHealth)
    {
        currentHealth = newHealth;
    }

    public roundStateType getRoundState()
    {
        return roundState;
    }


    /// <summary>
    /// Grab session data any time (e.g. for Firebase upload).
    /// </summary>
    public bool acceptsShot(int lane,bool prediction) => !isPractice || (tutorialDirector.instance != null && tutorialDirector.instance.acceptShot(lane,prediction));
    public void resetPractice()
    {
        if(!isPractice) return;
        stopRoundActivity(); clearPracticeHazards();
        currentHealth=100; aura=0; consecutiveCorrectPredictions=0; isGameActive=true;
        roundState=roundStateType.resolved; isSecondGuessWindow=false; practiceInputEnabled=false;
        sessionData=new gameSessionData { results=new List<sequenceResult>(), playerName="Training simulation" };
        healthBar.instance.initialize(100);
        overlayObj.SetActive(false);starfieldEffect.SetActive(true);
        playerController.clearHeldInput(true);
        onHealthChanged?.Invoke();onAuraChanged?.Invoke(0);onXpChanged?.Invoke(0);onGameStarted?.Invoke();
    }
    public void practiceRound(int lane,bool prediction=true)
    {
        if(!isPractice) return;
        stopRoundActivity();clearPracticeHazards();
        currentQuadrant=lane;predictedQuadrant=-1;predictionClickTime=-1;cometSpawnTime=-1;
        roundStartTime=Time.time;roundState=prediction?roundStateType.prediction:roundStateType.cometActive;
        secondGuessQuadrant=-1;secondGuessRecorded=false;predictionPenaltyApplied=false;isSecondGuessWindow=false;
        onRoundStart?.Invoke(lane);playerController.clearHeldInput(true);
        if(!prediction) spawnComet(lane);
    }
    public void clearPracticeHazards()
    {
        if(!isPractice) return;
        playerController.clearHeldInput(true);
        activeComet = null;
        foreach(var item in FindObjectsByType<cometBehavior>(FindObjectsSortMode.None)) {item.gameObject.SetActive(false);Destroy(item.gameObject);}
    }
    private void OnDestroy() { if(instance==this) instance=null; }
    public gameSessionData getSessionData() => sessionData;
}

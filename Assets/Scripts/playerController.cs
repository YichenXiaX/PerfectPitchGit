using UnityEngine;
using UnityEngine.InputSystem;

public class playerController : MonoBehaviour
{
    [UnityEngine.Serialization.FormerlySerializedAs("celebrationVFX")] public celebrationVfx celebrationVfx;
    [UnityEngine.Serialization.FormerlySerializedAs("laserVFX")] public laserBeamVfx laserVfx;
    public chargingBeam chargingBeamPrefab;
    public chargingBeam backupBeam { get; private set; }
    public Transform firePoint;
    public AudioSource correctLaserSound, normalLaserSound;
    [UnityEngine.Serialization.FormerlySerializedAs("teleportVFX")] public teleportVfx teleportVfx;
    [Tooltip("Minimum gameplay seconds between weapon activations. Releasing or switching lanes cannot bypass this cooldown.")]
    [Min(heldFireState.minimumInterval)] public float shotInterval = .20f;
    public event System.Action<int,bool> onShotFired;
    public event System.Action<int> onChargeStarted;
    private readonly heldFireState fireState = new heldFireState();
    private InputAction[] laneActions;
    private gameManager manager;
    private settingsUi settings;
    private bool hasPredictedThisRound;
    private int currentQuadrant => fireState.lane;
    private bool switchedAfterPrediction;
    private bool activeLeftHanded;
    private bool focused = true;
    public static bool fireHeld => Keyboard.current != null && Keyboard.current.fKey.isPressed;
    public bool inputBlocked => !focused || !isActiveAndEnabled || Time.timeScale <= 0 || manager == null || !manager.isGameActive || manager.roundState == gameManager.roundStateType.resolved || (manager.isPractice && !manager.practiceInputEnabled) || accountUi.isBlocking || (settings != null && settings.settingPanel != null && settings.settingPanel.activeInHierarchy);
    private void Start()
    {
        manager = gameManager.instance;
        settings = FindFirstObjectByType<settingsUi>(FindObjectsInactive.Include);
        if(manager != null) manager.onRoundStart += handleRoundStart;
        if (chargingBeamPrefab != null)
        {
            backupBeam = Instantiate(chargingBeamPrefab, firePoint);
            backupBeam.initialize(this, manager);
        }
        activeLeftHanded = controlLayout.leftHanded;
        bindKeys();
    }
    private void bindKeys()
    {
        if(laneActions != null) foreach(var action in laneActions) action.Dispose();
        laneActions = new InputAction[4];
        for(int i=0;i<4;i++)
        {
            int lane=i;
            var key=controlLayout.key(i,activeLeftHanded);
            string keyName=Keyboard.current != null ? Keyboard.current[key].name : key.ToString();
            var action=new InputAction("lane"+i,InputActionType.Button,"<Keyboard>/"+keyName);
            action.performed += context => selectLane(lane);
            action.Enable(); laneActions[i]=action;
        }
        clearHeldInput(true);
    }
    // InputActions preserve event order, including multiple key presses in a frame.
    private void selectLane(int lane)
    {
        if(inputBlocked || activeLeftHanded != controlLayout.leftHanded) return;
        if (lane != currentQuadrant) backupBeam?.stopCharging();
        if(hasPredictedThisRound && lane != currentQuadrant) switchedAfterPrediction=true;
        fireState.select(lane);
        var position=transform.position; position.x=manager.getLaneX(lane);
        transform.position=position; moveShip(position);
    }
    private void Update()
    {
        if(activeLeftHanded != controlLayout.leftHanded) { activeLeftHanded=controlLayout.leftHanded; bindKeys(); }
        handleShoot();
    }
    private void LateUpdate()
    {
        // An overlay or a resolved round can begin after this controller's Update.
        if (inputBlocked) clearHeldInput(false);

        // Keep the selected lane aligned after resizing or a delayed teleport effect.
        if (manager != null && manager.isGameActive && currentQuadrant >= 0)
        {
            var position = transform.position;
            position.x = manager.getLaneX(currentQuadrant);
            transform.position = position;
        }
    }
    private void OnValidate() { if(float.IsNaN(shotInterval) || float.IsInfinity(shotInterval)) shotInterval=.2f; shotInterval=Mathf.Max(heldFireState.minimumInterval,shotInterval); }
    private void OnApplicationFocus(bool value) { focused=value; clearHeldInput(false); }
    private void OnDisable() { clearHeldInput(false); }
    private void OnDestroy()
    {
        if(manager != null) manager.onRoundStart -= handleRoundStart;
        if(laneActions != null) foreach(var action in laneActions) action.Dispose();
    }
    public void clearHeldInput(bool clearLane)
    {
        fireState.reset(clearLane);
        backupBeam?.stopCharging();
    }
    private void handleRoundStart(int quadrant) { hasPredictedThisRound=false; switchedAfterPrediction=false; clearHeldInput(false); }
    public void handleShoot()
    {
        bool held=currentQuadrant>=0 && Keyboard.current != null && Keyboard.current[controlLayout.key(currentQuadrant,activeLeftHanded)].isPressed;
        if (!fireState.eligible(fireHeld, held, inputBlocked))
        {
            backupBeam?.stopCharging();
            return;
        }

        if (hasPredictedThisRound && backupBeam != null && backupBeam.isCharging)
        {
            backupBeam.advance(Time.deltaTime);
            return;
        }

        if (!fireState.tick(Time.timeAsDouble, shotInterval, fireHeld, held, false)) return;
        int firedLane = currentQuadrant;
        if (!manager.acceptsShot(firedLane, !hasPredictedThisRound)) return;

        if (!hasPredictedThisRound)
        {
            hasPredictedThisRound = true;
            manager.onPlayerPrediction(firedLane);
            onShotFired?.Invoke(firedLane, true);
            return;
        }

        if (backupBeam == null) return;
        backupBeam.beginCharge();
        normalLaserSound.Play();

        // Record intent when charging actually begins, not when the beam reaches
        // a visible target. The manager keeps only the first pre-spawn choice.
        if (switchedAfterPrediction && manager.isSecondGuessWindow)
            manager.onSecondGuess(firedLane);

        onChargeStarted?.Invoke(firedLane);
    }
    public void fancyShot()
    {
        correctLaserSound.Play(); //play sound effect
        onCorrectPrediction();
    }

    public void onCorrectPrediction()
    {
        Vector2 screenPos = RectTransformUtility.WorldToScreenPoint(
            Camera.main, firePoint.position
        );

        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            celebrationVfx.canvas.GetComponent<RectTransform>(),
            screenPos,
            celebrationVfx.canvas.worldCamera,
            out Vector2 canvasPos
        );

        celebrationVfx.play(canvasPos);

        laserVfx.fire();
    }

    void moveShip(Vector3 newPosition)
    {
        teleportVfx.teleport(newPosition);
    }


    public void failedPredictionShot()
    {
        // A missed prediction keeps its sound; backup damage comes only from
        // the held beam. No projectile is left behind in this lane.
        normalLaserSound.Play();
    }


    //getters & setters
    public bool getHasPredictedThisRound()
    {
        return hasPredictedThisRound;
    }
    public void setHasPredictedThisRound(bool predicted)
    {
        hasPredictedThisRound = predicted;
    }

    public int getPlayerQuadrant()
    {
        return currentQuadrant;
    }
}

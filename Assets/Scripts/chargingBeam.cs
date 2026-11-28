using UnityEngine;

// One continuous backup weapon. Its visible reach is also its collision reach.
public class chargingBeam : MonoBehaviour
{
    [Header("Charge")]
    [Tooltip("Gameplay seconds of uninterrupted holding needed to reach full length.")]
    [Min(.1f)] public float fullChargeSeconds = 1f;
    [Tooltip("Maximum reach in world units, measured from the existing fire point.")]
    [Min(.1f)] public float beamLength = 10.5f;

    [Header("Appearance")]
    public LineRenderer core, glow;

    public bool isCharging { get; private set; }
    public float charge { get; private set; }
    public float currentLength => beamLength * charge;

    private playerController player;
    private gameManager manager;
    private readonly RaycastHit2D[] hits = new RaycastHit2D[32];

    public void initialize(playerController owner, gameManager game)
    {
        player = owner;
        manager = game;
        stopCharging();
    }

    public void beginCharge()
    {
        // Starting in another lane never inherits the previous lane's energy.
        stopCharging();
        isCharging = true;
    }

    public void advance(float deltaTime)
    {
        if (!isCharging) return;
        if (player == null || player.inputBlocked)
        {
            stopCharging();
            return;
        }

        charge = Mathf.Clamp01(charge + Mathf.Max(0f, deltaTime) / fullChargeSeconds);
        Vector3 start = player.firePoint.position;
        Vector3 direction = player.firePoint.up;
        Vector3 end = start + direction * currentLength;
        draw(start, end);

        // This ray has no lingering projectile and cannot protect a previous lane.
        // Ignore the ship and boundary triggers; only this round's comet can resolve it.
        var filter = new ContactFilter2D { useTriggers = true };
        int count = Physics2D.Raycast(start, direction, filter, hits, currentLength);
        for (int i = 0; i < count; i++)
        {
            var comet = hits[i].collider.GetComponentInParent<cometBehavior>();
            if (comet == null || comet.gameObject != manager.activeComet) continue;

            stopCharging();
            manager.interceptComet(comet.gameObject);
            return;
        }
    }

    private void draw(Vector3 start, Vector3 end)
    {
        float pulse = 1f + Mathf.Sin(Time.time * 24f) * .06f;
        setLine(glow, start, end, Mathf.Lerp(.14f, .32f, charge) * pulse);
        setLine(core, start, end, Mathf.Lerp(.035f, .09f, charge) * pulse);
    }

    private void setLine(LineRenderer line, Vector3 start, Vector3 end, float width)
    {
        line.enabled = currentLength > 0f;
        line.widthMultiplier = width;
        line.SetPosition(0, start);
        line.SetPosition(1, end);
    }

    public void stopCharging()
    {
        isCharging = false;
        charge = 0f;
        if (core != null) core.enabled = false;
        if (glow != null) glow.enabled = false;
    }

    private void OnDisable()
    {
        stopCharging();
    }

    private void OnValidate()
    {
        if (float.IsNaN(fullChargeSeconds) || float.IsInfinity(fullChargeSeconds)) fullChargeSeconds = 1f;
        if (float.IsNaN(beamLength) || float.IsInfinity(beamLength)) beamLength = 10.5f;
        fullChargeSeconds = Mathf.Max(.1f, fullChargeSeconds);
        beamLength = Mathf.Max(.1f, beamLength);
    }
}

using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Mermaid: knows whether it is in water. In water it plays Swim instead of
/// Move/Flee/Angry and SwimIdle instead of Idle (each only if the variant has
/// frames for it), and moves at Water Speed; on land at Land Speed. With Seeks
/// Water it also prefers water: its wander legs head for (and stay in) water,
/// and it flees into water - but never past the player (Player Deadzone).
/// Without it, it only changes look and speed.
///
/// "In water" = it stands on the NavMesh area named Water Area (Window > AI >
/// Navigation > Areas). Mark the water with a NavMeshModifier (Override Area)
/// on the water meshes, or a NavMeshModifierVolume around a pond, and rebake
/// the NavMeshSurface. No colliders or triggers involved - and water targets
/// found this way are always reachable, since they come from the NavMesh itself.
/// </summary>
public class Swimmer : CreatureBehaviour
{
    [Header("Water")]
    [Tooltip("The NavMesh area that counts as water.")]
    [SerializeField] private string waterAreaName = "Water";
    [Tooltip("The water/land state must hold this long before it switches, so it doesn't flicker along the shore.")]
    [SerializeField, Min(0f)] private float switchDelay = 0.2f;

    [Header("Speed")]
    [Tooltip("Speed multiplier in water (wandering, fleeing and chasing).")]
    [SerializeField, Min(0f)] private float waterSpeedMultiplier = 1.5f;
    [Tooltip("Speed multiplier on land.")]
    [SerializeField, Min(0f)] private float landSpeedMultiplier = 0.6f;

    [Header("Seeking water")]
    [Tooltip("Prefers water: wander legs head for water (and stay in it), and it flees into water. Off = only the look and speed change.")]
    [SerializeField] private bool seeksWater = true;
    [Tooltip("How often a wander leg goes to/through water (the rest are ordinary legs).")]
    [SerializeField, Range(0f, 1f)] private float waterPreference = 0.9f;
    [Tooltip("How far it looks for water, as a multiple of the species' wander radius.")]
    [SerializeField, Min(0.1f)] private float searchRadiusMultiplier = 2f;
    [Tooltip("Flees to water when it notices the player (water the player isn't closer to), and keeps to water while fleeing.")]
    [SerializeField] private bool fleesIntoWater = true;
    [Tooltip("How far it looks for water to flee into.")]
    [SerializeField, Min(0f)] private float fleeSearchRadius = 20f;
    [Tooltip("How far above or below itself it looks for water (water often lies well below the banks).")]
    [SerializeField, Min(1f)] private float verticalReach = 20f;
    [Tooltip("It never heads for water whose way there passes within this distance of the player (it picks other water, or flees the ordinary way). Measured along its NavMesh path, ignoring height. 0 = off.")]
    [SerializeField, Min(0f)] private float playerDeadzone = 3f;
    [Tooltip("How many NavMesh points it tries per search.")]
    [SerializeField, Min(1)] private int candidates = 10;

    private const float CheckInterval = 0.1f;
    private const float FleeRetargetInterval = 0.5f;

    private int waterMask;
    private bool inWater;
    private float pendingTime;
    private float checkTimer;

    private NavMeshPath path;
    private readonly System.Collections.Generic.List<Vector3> found = new System.Collections.Generic.List<Vector3>();

    private Vector3 fleeTarget;
    private bool hasFleeTarget;
    private float fleeRetargetTimer;

    /// <summary>Standing in water right now (after Switch Delay).</summary>
    public bool IsInWater => inWater;

    protected override void OnBound()
    {
        int area = NavMesh.GetAreaFromName(waterAreaName);
        waterMask = area >= 0 ? 1 << area : 0;
        if (waterMask == 0)
            Debug.LogWarning($"{name}: Swimmer can't find the NavMesh area '{waterAreaName}' - add it under Window > AI > Navigation > Areas.", this);
        if (AI.Data != null && AI.Data.movementMode == CreatureMovementMode.Flying)
            Debug.LogWarning($"{name}: Swimmer needs a ground creature (NavMeshAgent) - it does nothing for a flying one.", this);

        inWater = ReadWater() ?? false;
    }

    private void Update()
    {
        if (fleeRetargetTimer > 0f) fleeRetargetTimer -= Time.deltaTime;

        checkTimer -= Time.deltaTime;
        if (checkTimer > 0f) return;
        checkTimer = CheckInterval;

        bool? reading = ReadWater();
        if (reading == null || reading.Value == inWater)
        {
            pendingTime = 0f;
            return;
        }

        pendingTime += CheckInterval;
        if (pendingTime < switchDelay) return;

        pendingTime = 0f;
        inWater = reading.Value;
        AI.RefreshAnimation();
        AI.RefreshSpeed();
    }

    /// <summary>The NavMesh area under the creature: true = water. Null while it's off the NavMesh (climbing, no NavMesh...).</summary>
    private bool? ReadWater()
    {
        if (waterMask == 0 || !TryGetGround(out NavMeshHit hit)) return null;
        return (hit.mask & waterMask) != 0;
    }

    /// <summary>The NavMesh point under the creature. False while it's off the NavMesh (climbing, no NavMesh...).</summary>
    private bool TryGetGround(out NavMeshHit hit)
    {
        hit = default;
        var agent = AI.Agent;
        if (agent == null || !agent.enabled || !agent.isOnNavMesh) return false;

        // The pivot may float above the mesh by the agent's Base Offset (the Mermaid's is 3): reach down that far -
        // the closest NavMesh point is then the one right under it.
        float reach = 0.5f + Mathf.Abs(agent.baseOffset * transform.lossyScale.y);
        return NavMesh.SamplePosition(agent.nextPosition, out hit, reach, NavMesh.AllAreas);
    }

    // ---------------- Look and speed ----------------

    public override float GetSpeedMultiplier(CreatureAI.State state) => inWater ? waterSpeedMultiplier : landSpeedMultiplier;

    public override CreatureAnimState RemapAnimation(CreatureAnimState state)
    {
        if (!inWater) return state;

        switch (state)
        {
            case CreatureAnimState.Move:
            case CreatureAnimState.Flee:
            case CreatureAnimState.Angry:
                return CreatureAnimState.Swim;
            case CreatureAnimState.Idle:
                return CreatureAnimState.SwimIdle;
            default:
                return state;
        }
    }

    // ---------------- Seeking water ----------------

    public override bool TryPickWanderTarget(Vector3 center, float radius, out Vector3 target)
    {
        target = default;
        if (!seeksWater || waterMask == 0 || Random.value > waterPreference) return false;

        // Around its home first; a critter that strayed far from it looks around itself too.
        float searchRadius = radius * searchRadiusMultiplier;
        return TryFindWater(center, searchRadius, null, out target)
            || TryFindWater(transform.position, searchRadius, null, out target);
    }

    public override bool TryGetFleeTarget(out Vector3 target)
    {
        target = default;
        if (!seeksWater || !fleesIntoWater || waterMask == 0 || AI.Player == null) return false;

        if (fleeRetargetTimer <= 0f)
        {
            fleeRetargetTimer = FleeRetargetInterval;
            hasFleeTarget = FindFleeWater(out fleeTarget);
        }

        target = fleeTarget;
        return hasFleeTarget;
    }

    public override void OnStateEntered(CreatureAI.State state)
    {
        if (state != CreatureAI.State.Flee) return;
        fleeRetargetTimer = 0f; // a new flee picks fresh water
        hasFleeTarget = false;
    }

    /// <summary>
    /// On land: the nearest water the player isn't closer to and doesn't stand in the way of (Player Deadzone). In
    /// water: a water spot away from the player, so it keeps to the water. False = flee normally.
    /// </summary>
    private bool FindFleeWater(out Vector3 target)
    {
        Vector3 player = AI.Player.position;
        Vector3 away = transform.position - player;
        away.y = 0f;
        away = away.sqrMagnitude > 0.01f ? away.normalized : transform.forward;

        if (inWater)
        {
            float distance = AI.Data.fleeDistance;
            float playerDistance = HorizontalDistance(transform.position, player);
            return TryFindWater(transform.position + away * distance, distance, p => HorizontalDistance(p, player) > playerDistance, out target);
        }

        return TryFindWater(transform.position, fleeSearchRadius, p => HorizontalDistance(p, player) > HorizontalDistance(p, transform.position), out target, nearest: true);
    }

    /// <summary>
    /// Water points on the NavMesh within radius of around (the nearest water to random spots, up to Vertical Reach
    /// above or below - a pond below a bank is found): a random acceptable one, or with nearest the one closest to
    /// the creature. Water whose way there passes the player (Player Deadzone) is never chosen.
    /// </summary>
    private bool TryFindWater(Vector3 around, float radius, System.Func<Vector3, bool> accept, out Vector3 target, bool nearest = false)
    {
        target = default;
        found.Clear();

        for (int i = 0; i < candidates; i++)
        {
            Vector2 offset = Random.insideUnitCircle * radius;
            Vector3 probe = new Vector3(around.x + offset.x, around.y, around.z + offset.y);
            if (!NavMesh.SamplePosition(probe, out NavMeshHit hit, verticalReach, waterMask)) continue;
            if (accept != null && !accept(hit.position)) continue;
            found.Add(hit.position);
        }

        // Closest first when asked (fleeing). The path check is the expensive part, so it stops at the first that passes.
        if (nearest) found.Sort((a, b) => HorizontalDistance(a, transform.position).CompareTo(HorizontalDistance(b, transform.position)));

        foreach (var point in found)
        {
            if (!WayAvoidsPlayer(point)) continue;
            target = point;
            return true;
        }

        return false;
    }

    /// <summary>
    /// False if the player stands within Player Deadzone of the way to target: along the NavMesh path when one can be
    /// worked out, else the straight line. Distances ignore height (a player on the bank above still blocks it).
    /// </summary>
    private bool WayAvoidsPlayer(Vector3 target)
    {
        var player = AI.Player;
        if (playerDeadzone <= 0f || player == null) return true;

        Vector3 from = TryGetGround(out NavMeshHit ground) ? ground.position : transform.position;
        if (path == null) path = new NavMeshPath();

        int areaMask = AI.Agent != null ? AI.Agent.areaMask : NavMesh.AllAreas;
        bool hasPath = NavMesh.CalculatePath(from, target, areaMask, path) && path.status != NavMeshPathStatus.PathInvalid && path.corners.Length >= 2;
        if (!hasPath) return HorizontalDistanceToSegment(player.position, from, target) > playerDeadzone;

        var corners = path.corners;
        for (int i = 1; i < corners.Length; i++)
            if (HorizontalDistanceToSegment(player.position, corners[i - 1], corners[i]) <= playerDeadzone) return false;
        return true;
    }

    private static float HorizontalDistanceToSegment(Vector3 point, Vector3 a, Vector3 b)
    {
        Vector2 p = new Vector2(point.x, point.z), from = new Vector2(a.x, a.z), to = new Vector2(b.x, b.z);
        Vector2 segment = to - from;
        float t = segment.sqrMagnitude > 0.0001f ? Mathf.Clamp01(Vector2.Dot(p - from, segment) / segment.sqrMagnitude) : 0f;
        return Vector2.Distance(p, from + segment * t);
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }
}

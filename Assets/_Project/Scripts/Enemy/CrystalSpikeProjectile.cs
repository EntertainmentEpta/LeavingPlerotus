using UnityEngine;

[RequireComponent(typeof(Collider))]
public class CrystalSpikeProjectile : ShieldProjectile
{
    protected override int ReflectedDamage => damage;
    protected override void Redirect(Vector3 aim)
    {
        direction = aim;
        transform.forward = aim;
        if (rb != null && !rb.isKinematic) rb.linearVelocity = aim * speed;
    }
    [HideInInspector] public int damage = 8;
    [HideInInspector] public bool emitStarElectricTrail = false;
    [HideInInspector] public float electricTrailDuration = 1.6f;

    private Vector3 direction = Vector3.forward;
    private float speed = 20f;
    private float lifetime = 4f;
    private Rigidbody rb;
    private Vector3 lastTrailPos;
    private bool hasTrailPos = false;

    // Trajetória orgânica / levemente teleguiada (para a Rajada Star do Boss!)
    private Transform homingTarget;
    private Vector3 homingOffset;
    private float curvePhaseDelay = 0f;
    private float homingActiveDuration = 0f;
    private float homingTurnRateDeg = 55f;
    private float flightElapsed = 0f;

    public void Launch(Vector3 direction, float speed, float lifetime)
    {
        this.direction = direction.normalized;
        this.speed = speed;
        this.lifetime = lifetime;
        this.homingTarget = null;
        this.flightElapsed = 0f;

        if (rb != null && !rb.isKinematic)
        {
            rb.linearVelocity = this.direction * this.speed;
        }

        if (lifetime > 0f)
        {
            Destroy(gameObject, lifetime);
        }
    }

    public void LaunchCurved(Vector3 initialDir, Transform target, Vector3 randomAimOffset, float speed, float lifetime, float flareTime = 0.22f, float homingDuration = 0.65f, float turnDegPerSec = 58f)
    {
        this.direction = initialDir.normalized;
        this.speed = speed;
        this.lifetime = lifetime;
        this.homingTarget = target;
        this.homingOffset = randomAimOffset;
        this.curvePhaseDelay = flareTime;
        this.homingActiveDuration = homingDuration;
        this.homingTurnRateDeg = turnDegPerSec;
        this.flightElapsed = 0f;

        transform.rotation = Quaternion.LookRotation(this.direction, Vector3.up);
        if (rb != null && !rb.isKinematic)
        {
            rb.linearVelocity = this.direction * this.speed;
        }

        if (lifetime > 0f)
        {
            Destroy(gameObject, lifetime);
        }
    }

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.useGravity = false;
        }

        Collider col = GetComponent<Collider>();
        if (col != null)
        {
            col.isTrigger = true;
        }
    }

    private void Update()
    {
        flightElapsed += Time.deltaTime;

        // Curva orgânica suave em direção ao player (sem ser teleguiado robótico — nunca gira 180° atrás dele!)
        if (!IsFriendly && homingTarget != null && flightElapsed >= curvePhaseDelay && flightElapsed <= (curvePhaseDelay + homingActiveDuration))
        {
            Vector3 desiredPoint = homingTarget.position + Vector3.up * 1.15f + homingOffset;
            Vector3 desiredDir = desiredPoint - transform.position;
            desiredDir.y = Mathf.Clamp(desiredDir.y, -1.2f, 1.2f);
            if (desiredDir.sqrMagnitude > 0.05f)
            {
                desiredDir.Normalize();
                // Só corrige suavemente se o alvo ainda estiver à frente (< 80°)
                if (Vector3.Angle(direction, desiredDir) < 80f)
                {
                    float maxRadians = homingTurnRateDeg * Mathf.Deg2Rad * Time.deltaTime;
                    direction = Vector3.RotateTowards(direction, desiredDir, maxRadians, 0f).normalized;
                    transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
                    if (rb != null && !rb.isKinematic)
                    {
                        rb.linearVelocity = direction * speed;
                    }
                }
            }
        }

        if (rb == null || rb.isKinematic)
        {
            transform.position += direction * speed * Time.deltaTime;
        }

        if (emitStarElectricTrail && !IsFriendly)
        {
            if (!hasTrailPos)
            {
                lastTrailPos = transform.position;
                hasTrailPos = true;
            }
            else if (Vector3.Distance(lastTrailPos, transform.position) >= 1.15f)
            {
                Vector3 rear = transform.position - direction * 0.55f;
                ElectricTrailVFX.CreateTrailSegment(lastTrailPos, rear, 0, electricTrailDuration, null);
                lastTrailPos = rear;
            }
        }
    }

    private void HandleHit(GameObject hitObject)
    {
        if (hitObject == null || HandleShieldContact(hitObject)) return;
        if (owner != null && (hitObject == owner || hitObject.transform.IsChildOf(owner.transform))) return;

        PlayerHealth playerHealth = hitObject.GetComponent<PlayerHealth>();
        if (playerHealth == null) playerHealth = hitObject.GetComponentInParent<PlayerHealth>();
        if (playerHealth != null)
        {
            playerHealth.TakeDamage(damage, owner != null ? owner : gameObject);
            VFXManager.Play(VFXType.ImpactEyeCandy, transform.position, Quaternion.identity);
            Destroy(gameObject);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        HandleHit(other.gameObject);
    }

    private void OnCollisionEnter(Collision collision)
    {
        HandleHit(collision.gameObject);
    }
}

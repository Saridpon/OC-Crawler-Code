using UnityEngine;

// Flies one PNG along an AircraftFlightData path, then removes itself. Presentation only.
public class AircraftFlight : MonoBehaviour
{
    [SerializeField] SpriteRenderer art;
    AircraftFlightData data;
    Vector3 target;
    float elapsed, yaw, left, right;
    int side, turn;
    bool repeat;

    public Vector3 MuzzlePoint => transform.TransformPoint(data.projectileSpawnPoint * data.aircraftScale);
    public Vector3 VfxPoint => transform.TransformPoint(data.vfxSpawnPoint * data.aircraftScale);
    public Vector3 Heading => transform.right;
    int Way => turn % 2 == 0 ? side : -side;

    // Without a sprite the flight is invisible, but its trail, drops and timing still run.
    public void Begin(AircraftFlightData flight, Vector3 over, int forward, bool again)
    {
        data = flight;
        target = over;
        repeat = again;
        side = flight.direction == FlightDirection.Auto ? forward : flight.direction == FlightDirection.LeftToRight ? 1 : -1;
        art.sprite = flight.aircraftSprite;
        art.sortingLayerName = flight.sortingLayer;
        art.sortingOrder = flight.sortingOrder;
        if (art.sprite)
        {
            var bounds = art.sprite.bounds;
            float scale = flight.aircraftScale / Mathf.Max(.01f, bounds.size.x);
            art.transform.localScale = Vector3.one * scale;
            art.transform.localPosition = new Vector3(flight.spriteFacesLeft ? bounds.center.x : -bounds.center.x, -bounds.center.y, 0) * scale;
            art.flipX = flight.spriteFacesLeft;
        }
        var cam = Camera.main;
        float depth = cam ? over.z - cam.transform.position.z : 0;
        left = (cam ? cam.ViewportToWorldPoint(new Vector3(0, .5f, depth)).x : over.x - 9) - flight.aircraftScale * .55f;
        right = (cam ? cam.ViewportToWorldPoint(new Vector3(1, .5f, depth)).x : over.x + 9) + flight.aircraftScale * .55f;
        yaw = side > 0 ? 0 : 180;
        Pose(0);
    }

    // Ends repeated flybys after the current one.
    public void Leave() => repeat = false;

    void LateUpdate()
    {
        elapsed += Time.deltaTime;
        if (elapsed >= data.Duration)
        {
            if (!repeat) { Destroy(gameObject); return; }
            elapsed -= data.Duration;
            turn++;
            yaw = Way > 0 ? 0 : 180;
        }
        Pose(Mathf.Clamp01(data.animationCurve.Evaluate(elapsed / data.Duration)));
    }

    void Pose(float p)
    {
        var at = At(p);
        var move = At(Mathf.Min(1, p + .01f)) - At(Mathf.Max(0, p - .01f));
        // Turning round shows as a yaw, which never distorts the drawing itself.
        if (Mathf.Abs(move.x) > .002f)
            yaw = Mathf.MoveTowards(yaw, move.x > 0 ? 0 : 180, 620 * data.flightSpeed * Time.deltaTime);
        float climb = Mathf.Atan2(move.y, Mathf.Abs(move.x) + .02f) * Mathf.Rad2Deg;
        float sway = Mathf.Sin(p * Mathf.PI * 4) * data.bankAngle * .2f;
        transform.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, data.rotation + Mathf.Clamp(climb, -data.bankAngle, data.bankAngle) + sway));
    }

    Vector3 At(float p)
    {
        var over = target + new Vector3(data.targetPosition.x * Way, data.flightHeight + data.targetPosition.y, 0);
        Vector3 Edge(bool entry)
        {
            var offset = entry ? data.entryPosition : data.exitPosition;
            float x = entry == Way > 0 ? left : right;
            return new Vector3(x + offset.x * Way, over.y + offset.y, over.z);
        }
        Vector3 start = Edge(true), end = Edge(false);
        float arrive = data.arriveAt, leave = data.path == FlightPath.Flyby ? arrive : Mathf.Max(arrive, data.leaveAt);
        float hold = leave - arrive;
        // Speed at the target: a flyby keeps going, a hover stops, a circle already moves along the ring.
        var through = data.path switch
        {
            FlightPath.Flyby => end - start,
            FlightPath.Circle when hold > .001f => new Vector3(Way * data.circleRadius * Mathf.PI * 2 * data.circles / hold, 0, 0),
            _ => Vector3.zero
        };
        if (p < arrive) return Curve(start, over, (over - start) / arrive, through, p / arrive, arrive);
        if (p > leave) return Curve(over, end, through, (end - over) / (1 - leave), (p - leave) / (1 - leave), 1 - leave);
        if (hold < .001f) return over;
        float t = (p - arrive) / hold;
        if (data.path == FlightPath.Hover) return over + Vector3.up * (.12f * Mathf.Sin(t * Mathf.PI * 2));
        float angle = t * Mathf.PI * 2 * data.circles;
        return over + new Vector3(Way * Mathf.Sin(angle), .3f * (1 - Mathf.Cos(angle)), 0) * data.circleRadius;
    }

    // Hermite curve. The two speeds are per unit of progress and length is the share of the flight.
    static Vector3 Curve(Vector3 a, Vector3 b, Vector3 speedA, Vector3 speedB, float t, float length)
    {
        float t2 = t * t, t3 = t2 * t;
        return a * (2 * t3 - 3 * t2 + 1) + speedA * length * (t3 - 2 * t2 + t) + b * (3 * t2 - 2 * t3) + speedB * length * (t3 - t2);
    }
}

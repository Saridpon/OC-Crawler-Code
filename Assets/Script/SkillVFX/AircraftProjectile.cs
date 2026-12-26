using UnityEngine;

// The sprite and trail of something dropped or fired by an aircraft. SkillVFXPlayer moves it.
public class AircraftProjectile : MonoBehaviour
{
    [SerializeField] SpriteRenderer art;
    [SerializeField] TrailRenderer trail;
    bool upright;

    public void Begin(AircraftFlightData flight, Vector3 velocity)
    {
        upright = flight.keepUpright;
        art.sprite = flight.projectileSprite;
        art.enabled = art.sprite;
        art.sortingLayerName = trail.sortingLayerName = flight.sortingLayer;
        art.sortingOrder = flight.sortingOrder + 2;
        trail.sortingOrder = flight.sortingOrder + 1;
        if (art.sprite) art.transform.localScale = Vector3.one * (flight.projectileScale / Mathf.Max(.01f, art.sprite.bounds.size.x));
        trail.time = flight.trailTime;
        trail.widthMultiplier = flight.trailWidth;
        trail.colorGradient = flight.trailColor;
        trail.emitting = flight.trailTime > 0;
        Place(transform.position, velocity);
    }

    public void Place(Vector3 at, Vector3 velocity) => transform.SetPositionAndRotation(at,
        upright ? Quaternion.identity : Quaternion.Euler(0, 0, Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg));

    // The trail fades out on its own.
    public void Finish()
    {
        art.enabled = false;
        trail.emitting = false;
        Destroy(gameObject, trail.time);
    }
}

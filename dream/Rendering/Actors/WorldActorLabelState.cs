using OpenTK.Mathematics;
using Dream.Rendering.Ui;

namespace Dream.Rendering.Actors;


public readonly record struct WorldActorLabelState(
    Vector3 WorldAnchor,
    string DisplayName,
    string HealthLabel,
    int ActorId = 0,
    int Level = 0,               // clamped to 1..ClientScenePresenter.MaxDisplayLevel by the builder
    int CurrentHealth = 0,
    int MaxHealth = 0,
    HoverDisposition Relation = HoverDisposition.Neutral);   // Hostile: enemy, Friendly: other player

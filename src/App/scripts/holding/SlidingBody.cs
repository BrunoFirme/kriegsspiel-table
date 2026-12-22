using Godot;

namespace KTable.App;

sealed partial class SlidingBody : RigidBody3D
{
    const float Grip = 0.8f, Gravity = 9.8f, SpinArm = 0.3f, LeastArm = 0.05f, Underneath = 0.5f;

    Vector3 _going, _struckAt;
    float _turning, _struckTurning, _arm = LeastArm;
    bool _moved;

    float _foot;

    public Vector2 Foot { set => (_foot, _arm) = (value.Length(), Mathf.Max(LeastArm, value.Length() * SpinArm)); }

    const float StirredBy = 0.02f;

    public bool Stirs(SlidingBody other)
    {
        float passed = (_struckAt with { Y = 0 }).Length() * Mass / (Mass + other.Mass);
        return passed * passed / (2 * Grip * Gravity * other.GravityScale) > StirredBy * other._foot;
    }

    public override void _IntegrateForces(PhysicsDirectBodyState3D state)
    {
        (_struckAt, _struckTurning) = (_going, _turning);
        float pull = GravityScale * Gravity * state.Step;
        float brake = _moved ? Grip * Mathf.Max(0, state.LinearVelocity.Y - _going.Y + pull) : 0;
        if (brake > 0) Slow(state, brake);
        (_going, _turning, _moved) = (state.LinearVelocity, state.AngularVelocity.Y, true);
    }

    void Slow(PhysicsDirectBodyState3D state, float brake)
    {
        var over = state.LinearVelocity - Carrying(state);
        over.Y = 0;
        float speed = over.Length(), used = Mathf.Min(speed, brake);
        if (speed > 0) state.LinearVelocity -= over * (used / speed);
        state.AngularVelocity = Vector3.Up * Mathf.MoveToward(state.AngularVelocity.Y, 0, (brake - used) / _arm);
    }

    static Vector3 Carrying(PhysicsDirectBodyState3D state)
    {
        var sum = Vector3.Zero;
        int under = 0;
        for (int i = 0; i < state.GetContactCount(); i++)
        {
            if (state.GetContactLocalNormal(i).Y < Underneath) continue;
            sum += state.GetContactColliderVelocityAtPosition(i);
            under++;
        }
        return under == 0 ? sum : sum / under;
    }

    public void StrikeAgain()
    {
        (_going, _turning) = (_struckAt, _struckTurning);
        SetDeferred(PropertyName.LinearVelocity, _struckAt);
        SetDeferred(PropertyName.AngularVelocity, Vector3.Up * _struckTurning);
    }
}

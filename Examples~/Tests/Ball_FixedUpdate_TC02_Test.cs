namespace LnDTests.Ball_FixedUpdate_TC02_Test
{
using UnityEngine;

public class BallTests
{
    private GameObject _instance;
    private Ball _ball;

    private Ball SetupBall(Vector2 initialVelocity, bool isStoped = false, float minSpeed = 3f, float maxSpeed = 10f)
    {
        _instance = new GameObject("Ball");
        _ball = _instance.AddComponent<Ball>();
        _ball.rb = _instance.AddComponent<Rigidbody2D>();

        _ball.isStoped = isStoped;
        _ball.minSpeed = minSpeed;
        _ball.maxSpeed = maxSpeed;
        _ball.rb.linearVelocity = initialVelocity;

        return _ball;
    }
}
}
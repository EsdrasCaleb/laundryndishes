namespace LnDTests.Paddle_LaunchBall_TC03_Test
{
using NUnit.Framework;
using UnityEngine;

public class PaddleLaunchBallTests
{

                [UnityEngine.TestTools.UnitySetUp]
                public System.Collections.IEnumerator LnDDefaultReloadScene()
                {
                    var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                    yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(scene.name, UnityEngine.SceneManagement.LoadSceneMode.Single);
                }

                [UnityEngine.TestTools.UnityTearDown]
                public System.Collections.IEnumerator LnDDefaultClearScene()
                {
                    var roots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects();
                    foreach (var go in roots)
                    {
                        if (go != null)
                        {
                            UnityEngine.Object.DestroyImmediate(go);
                        }
                    }
                    yield return null; 
                }
    private GameObject paddleGameObject;
    private GameObject ballGameObject;
    private Paddle paddle;
    private Ball ball;

    [SetUp]
    public void SetUp()
    {
        paddleGameObject = new GameObject("Paddle");
        paddle = paddleGameObject.AddComponent<Paddle>();

        ballGameObject = new GameObject("Ball");
        ball = ballGameObject.AddComponent<Ball>();
        ball.rb = ballGameObject.AddComponent<Rigidbody2D>();
        ball.initialSpeed = 5f;
        ball.isStoped = true;

        paddle.ball = ball;
    }

    [TearDown]
    public void TearDown()
    {
        if (paddleGameObject != null)
            Object.DestroyImmediate(paddleGameObject);
        if (ballGameObject != null)
            Object.DestroyImmediate(ballGameObject);
    }

    [Test]
    public void LaunchBall_WhenBallAssigned_SetsVelocityAndUnstopsBall()
    {
        // Act
        paddle.LaunchBall();

        // Assert
        Assert.IsFalse(ball.isStoped);
        Assert.Greater(Mathf.Abs(ball.rb.linearVelocity.x), 0.0001f);
        Assert.Greater(Mathf.Abs(ball.rb.linearVelocity.y), 0.0001f);
        Assert.AreEqual(Mathf.Abs(ball.initialSpeed), ball.rb.linearVelocity.magnitude, 0.0001f);
    }

    [Test]
    public void LaunchBall_WithNullBall_DoesNotThrow()
    {
        // Arrange
        paddle.ball = null;

        // Act & Assert
        Assert.DoesNotThrow(() => paddle.LaunchBall());
    }

    [Test]
    public void LaunchBall_WithNullRigidbody_DoesNotThrow()
    {
        // Arrange
        GameObject ballNoRbGameObject = new GameObject("BallNoRb");
        Ball ballNoRb = ballNoRbGameObject.AddComponent<Ball>();
        ballNoRb.initialSpeed = 5f;
        ballNoRb.isStoped = true;
        // Intentionally leave ballNoRb.rb = null

        paddle.ball = ballNoRb;

        // Act & Assert
        Assert.DoesNotThrow(() => paddle.LaunchBall());

        // Cleanup
        Object.DestroyImmediate(ballNoRbGameObject);
    }

    [Test]
    public void LaunchBall_RandomDirection_IsDiagonalWithCorrectMagnitude()
    {
        // Arrange
        bool quadrantPlusPlus = false;
        bool quadrantPlusMinus = false;
        bool quadrantMinusPlus = false;
        bool quadrantMinusMinus = false;

        // Act & Assert
        for (int i = 0; i < 50; i++)
        {
            paddle.LaunchBall();

            Vector2 velocity = ball.rb.linearVelocity;

            Assert.IsFalse(ball.isStoped, $"Iteration {i}: isStoped should be false after launch.");
            Assert.Greater(Mathf.Abs(velocity.x), 0.0001f, $"Iteration {i}: velocity.x should be non-zero.");
            Assert.Greater(Mathf.Abs(velocity.y), 0.0001f, $"Iteration {i}: velocity.y should be non-zero.");
            Assert.AreEqual(Mathf.Abs(ball.initialSpeed), velocity.magnitude, 0.0001f, $"Iteration {i}: magnitude should match initialSpeed.");

            if (velocity.x > 0f && velocity.y > 0f)
                quadrantPlusPlus = true;
            else if (velocity.x > 0f && velocity.y < 0f)
                quadrantPlusMinus = true;
            else if (velocity.x < 0f && velocity.y > 0f)
                quadrantMinusPlus = true;
            else if (velocity.x < 0f && velocity.y < 0f)
                quadrantMinusMinus = true;
        }

        // Assert all four diagonal branches were exercised
        Assert.IsTrue(quadrantPlusPlus, "(+,+) quadrant was not produced.");
        Assert.IsTrue(quadrantPlusMinus, "(+,-) quadrant was not produced.");
        Assert.IsTrue(quadrantMinusPlus, "(-,+) quadrant was not produced.");
        Assert.IsTrue(quadrantMinusMinus, "(-,-) quadrant was not produced.");
    }

    [Test]
    public void LaunchBall_WithNegativeInitialSpeed_UsesMagnitudeAndFlipsDirection()
    {
        // Arrange
        ball.initialSpeed = -5f;

        // Act
        paddle.LaunchBall();

        // Assert
        Assert.IsFalse(ball.isStoped);
        Assert.AreEqual(Mathf.Abs(ball.initialSpeed), ball.rb.linearVelocity.magnitude, 0.0001f);
        Assert.Greater(Mathf.Abs(ball.rb.linearVelocity.x), 0.0001f);
        Assert.Greater(Mathf.Abs(ball.rb.linearVelocity.y), 0.0001f);
    }
}
}
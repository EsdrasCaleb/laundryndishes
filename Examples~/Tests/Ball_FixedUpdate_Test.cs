namespace LnDTests.Ball_FixedUpdate_Test
{
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using System.Collections;

public class BallTests
{
    private Ball _ball;
    private Rigidbody2D _rb;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
yield return __LnDResetEnvironment();        SceneManager.LoadScene("Assets/com.esdrascaleb.laundryndishes/Examples/Scenes/Breakout.unity");
        yield return null;

        _ball = GameObject.Find("Ball").GetComponent<Ball>();
        Assert.IsNotNull(_ball);

        _rb = _ball.GetComponent<Rigidbody2D>();
        _ball.rb = _rb;
    }

    [UnityTest]
    public IEnumerator FixedUpdate_WhenIsStoppedTrue_VelocityRemainsUnchanged()
    {
        // Arrange
        _ball.isStoped = true;
        Vector2 initialVelocity = new Vector2(2f, 3f);
        _rb.linearVelocity = initialVelocity;

        // Act
        yield return new WaitForFixedUpdate();

        // Assert
        Assert.AreEqual(initialVelocity.x, _rb.linearVelocity.x, 0.0001f);
        Assert.AreEqual(initialVelocity.y, _rb.linearVelocity.y, 0.0001f);
    }

    [UnityTest]
    public IEnumerator FixedUpdate_WhenIsStoppedFalseAndVelocityZero_SetsMinSpeedUpward()
    {
        // Arrange
        _ball.isStoped = false;
        _rb.linearVelocity = Vector2.zero;

        // Act
        yield return new WaitForFixedUpdate();

        // Assert
        Vector2 expected = Vector2.up * _ball.minSpeed;
        Assert.AreEqual(expected.x, _rb.linearVelocity.x, 0.0001f);
        Assert.AreEqual(expected.y, _rb.linearVelocity.y, 0.0001f);
    }

    [UnityTest]
    public IEnumerator FixedUpdate_WhenIsStoppedFalseAndVelocityYZero_AddsSmallYVelocity()
    {
        // Arrange
        _ball.isStoped = false;
        _rb.linearVelocity = new Vector2(5f, 0f);

        // Act
        yield return new WaitForFixedUpdate();

        // Assert
        Assert.Greater(_rb.linearVelocity.y, 0f);
        Assert.Less(_rb.linearVelocity.y, 0.2f);
        Assert.AreEqual(5f, _rb.linearVelocity.magnitude, 0.001f);
    }

    [UnityTest]
    public IEnumerator FixedUpdate_WhenIsStoppedFalseAndVelocityBelowMinSpeed_ClampsToMinSpeed()
    {
        // Arrange
        _ball.isStoped = false;
        _rb.linearVelocity = new Vector2(1f, 0f);

        // Act
        yield return new WaitForFixedUpdate();

        // Assert
        Assert.AreEqual(_ball.minSpeed, _rb.linearVelocity.magnitude, 0.001f);
    }

    [UnityTest]
    public IEnumerator FixedUpdate_WhenIsStoppedFalseAndVelocityAboveMaxSpeed_ClampsToMaxSpeed()
    {
        // Arrange
        _ball.isStoped = false;
        _rb.linearVelocity = new Vector2(20f, 0f);

        // Act
        yield return new WaitForFixedUpdate();

        // Assert
        Assert.AreEqual(_ball.maxSpeed, _rb.linearVelocity.magnitude, 0.001f);
    }

    [UnityTest]
    public IEnumerator FixedUpdate_WhenIsStoppedFalse_UpdatesLastVelocity()
    {
        // Arrange
        _ball.isStoped = false;
        _rb.linearVelocity = new Vector2(4f, 2f);

        // Act
        yield return new WaitForFixedUpdate();

        // Assert
        Assert.AreEqual(_rb.linearVelocity.x, _ball.lastVelocity.x, 0.0001f);
        Assert.AreEqual(_rb.linearVelocity.y, _ball.lastVelocity.y, 0.0001f);
    }

                [UnityEngine.TestTools.UnityTearDown]
                public System.Collections.IEnumerator LnDDefaultTearDown()
                {
                    yield return __LnDResetEnvironment();
                }

                private System.Collections.IEnumerator __LnDResetEnvironment()
                {
                    var __lndCleanScene = UnityEngine.SceneManagement.SceneManager.CreateScene("__LnDClean_" + System.Guid.NewGuid().ToString("N"));
                    UnityEngine.SceneManagement.SceneManager.SetActiveScene(__lndCleanScene);

                    var __lndProbe = new UnityEngine.GameObject("__LnDDontDestroyProbe");
                    UnityEngine.Object.DontDestroyOnLoad(__lndProbe);
                    var __lndDontDestroyRoots = __lndProbe.scene.GetRootGameObjects();
                    UnityEngine.Object.DestroyImmediate(__lndProbe);

                    foreach (var __lndGo in __lndDontDestroyRoots)
                    {
                        if (__lndGo != null &&
                            __lndGo.name != "Code-based tests runner" &&
                            __lndGo.GetComponent("PlaymodeTestsController") == null)
                        {
                            UnityEngine.Object.DestroyImmediate(__lndGo);
                        }
                    }

                    yield return null;
                }
}
}
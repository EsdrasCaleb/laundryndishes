namespace LnDTests.Ball_Awake_TC01_Test
{
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class BallTests
{

                [UnityEngine.TestTools.UnitySetUp]
                public System.Collections.IEnumerator LnDDefaultSetUp()
                {
                    yield return __LnDResetEnvironment();
                }
    [UnityTest]
    public IEnumerator Awake_ActiveBall_AssignsAttachedRigidbody2D()
    {
        // Arrange: Load the scene containing the Ball GameObject
        SceneManager.LoadScene("Assets/com.esdrascaleb.laundryndishes/Examples/Scenes/Breakout.unity");
        yield return null;

        // Act: Awake is invoked automatically by Unity when the scene loads
        GameObject ballObject = GameObject.Find("Ball");

        // Assert: Verify the Ball GameObject exists before accessing its components
        Assert.IsNotNull(ballObject, "The Ball GameObject should be present in the loaded scene.");

        Ball ball = ballObject.GetComponent<Ball>();

        // Assert
        Assert.IsNotNull(ball, "The Ball component should exist on the Ball GameObject.");
        Assert.IsNotNull(ball.rb, "Ball.rb should not be null after Awake executes.");
        Assert.AreSame(ballObject.GetComponent<Rigidbody2D>(), ball.rb, "Ball.rb should reference the Rigidbody2D component attached to the Ball GameObject.");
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
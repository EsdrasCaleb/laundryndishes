namespace LnDTests.Ball_Awake_TC02_Test
{
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using System.Collections;

public class BallTest
{

                [UnityEngine.TestTools.UnitySetUp]
                public System.Collections.IEnumerator LnDDefaultSetUp()
                {
                    yield return __LnDResetEnvironment();
                }
    [UnityTest]
    public IEnumerator Awake_SceneLoad_AssignsAttachedRigidbody2D()
    {
        // Arrange
        SceneManager.LoadScene("Assets/com.esdrascaleb.laundryndishes/Examples/Scenes/Breakout.unity");
        yield return null;

        GameObject ballGameObject = GameObject.Find("Ball");
        Assert.IsNotNull(ballGameObject, "The Ball GameObject was not found in the Breakout scene.");

        Rigidbody2D attachedRigidbody = ballGameObject.GetComponent<Rigidbody2D>();
        Assert.IsNotNull(attachedRigidbody, "The Ball GameObject does not have a Rigidbody2D component attached.");

        Ball ball = ballGameObject.GetComponent<Ball>();
        Assert.IsNotNull(ball, "The Ball component was not found on the Ball GameObject.");

        // Act & Assert
        // The Ball is active in the scene snapshot, so Awake already executed during scene load.
        Assert.IsNotNull(ball.rb, "Ball.rb should not be null after Awake executes during scene load.");
        Assert.AreEqual(attachedRigidbody, ball.rb, "Ball.rb should reference the Rigidbody2D component attached to the Ball GameObject.");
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
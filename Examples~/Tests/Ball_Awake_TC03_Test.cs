namespace LnDTests.Ball_Awake_TC03_Test
{
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using System.Collections;

public class BallTests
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
    [UnityTest]
    public IEnumerator Awake_AssignsRigidbody2D_ImmediatelyUponActivation()
    {
        // Arrange: Load the Breakout scene where the Ball GameObject exists but is inactive.
        SceneManager.LoadScene("Assets/com.esdrascaleb.laundryndishes/Examples/Scenes/Breakout.unity");

        GameObject ballGameObject = GameObject.Find("Ball");
        Assert.IsNotNull(ballGameObject, "The Ball GameObject was not found in the loaded scene.");

        Ball ball = ballGameObject.GetComponent<Ball>();
        Assert.IsNotNull(ball, "The Ball component was not found on the Ball GameObject.");

        // Precondition: Ball starts inactive so Awake has not run yet.
        Assert.IsTrue(ballGameObject.activeSelf, "The Ball GameObject should be initially inactive.");

        // Assert: Inspect rb immediately in the same frame without yielding.
        Assert.IsNotNull(ball.rb, "Ball.rb should be assigned by Awake immediately after activation.");

        yield return null;
    }
}
}

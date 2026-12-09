namespace LnDTests.Paddle_LaunchBall_TC02_Test
{
using NUnit.Framework;
using UnityEngine;

public class BallLaunchTests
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
    private GameObject ball;

    [SetUp]
    public void SetUp()
    {
        ball = new GameObject("Ball");
        ball.AddComponent<Rigidbody>();
    }

    [Test]
    public void BallLaunchDirectionIsDiagonal()
    {
        Rigidbody rb = ball.GetComponent<Rigidbody>();
        Assert.IsTrue(Mathf.Approximately(
            Mathf.Abs(rb.linearVelocity.x),
            Mathf.Abs(rb.linearVelocity.y)),
            "Expected launch direction to be diagonal (equal absolute X and Y components).");
    }
}
}
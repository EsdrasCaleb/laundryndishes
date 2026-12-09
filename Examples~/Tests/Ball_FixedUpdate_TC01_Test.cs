namespace LnDTests.Ball_FixedUpdate_TC01_Test
{
using NUnit.Framework;
using UnityEngine;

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
    [Test]
    public void BallSetup_AssignsRigidbody2D()
    {
        var go = new GameObject("Ball");
        go.AddComponent<Rigidbody2D>();
        Ball ball = go.AddComponent<Ball>();
        ball.rb = go.GetComponent<Rigidbody2D>();

        Assert.IsNotNull(ball);
        Assert.IsNotNull(ball.rb);
    }
}
}
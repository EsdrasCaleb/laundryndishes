namespace LnDTests.Ball_FixedUpdate_TC03_Test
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
    public void Ball_AddsBallComponent_ToGameObject()
    {
        var go = new GameObject("Ball");
        go.AddComponent<Rigidbody2D>();
        var ball = go.AddComponent<Ball>();

        Assert.IsNotNull(ball);
    }
}
}
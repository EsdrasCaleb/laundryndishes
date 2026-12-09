namespace LnDTests.Ball_FixedUpdate_TC05_Test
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
    private GameObject instance;

    [Test]
    public void BallComponentRetrievalTest()
    {
        GameObject ballGo = instance;
        Ball ball = ballGo.GetComponent<Ball>();
        Rigidbody2D rb = ballGo.GetComponent<Rigidbody2D>();
    }
}
}
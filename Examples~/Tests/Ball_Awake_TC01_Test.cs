namespace LnDTests.Ball_Awake_TC01_Test
{
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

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
    public IEnumerator Awake_WithRigidbody2DComponent_AssignsRbReference()
    {
        // Arrange
        GameObject ballGameObject = new GameObject("Ball");
        Ball ball = ballGameObject.AddComponent<Ball>();
        Rigidbody2D attachedRigidbody = ballGameObject.AddComponent<Rigidbody2D>();

        // Explicitly unassign rb to verify precondition
        ball.rb = null;

        // Assert precondition: rb is null before Awake is called
        Assert.IsNull(ball.rb, "Ball.rb should be null before Awake is called.");

        // Act
        // Awake is invoked automatically by Unity; do not call lifecycle methods directly
        yield return null;

        // Assert
        Assert.IsNotNull(ball.rb, "Ball.rb should not be null after Awake.");
        Assert.AreEqual(attachedRigidbody, ball.rb, "Ball.rb should reference the Rigidbody2D attached to the same GameObject.");

        // Cleanup
        GameObject.Destroy(ballGameObject);
    }
}
}
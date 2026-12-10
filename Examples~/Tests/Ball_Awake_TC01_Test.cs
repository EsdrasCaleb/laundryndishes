namespace LnDTests.Ball_Awake_TC01_Test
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
    public IEnumerator Awake_AssignsRigidbody2D_WhenBallActivatedInScene()
    {
        // Arrange: Load the Breakout scene
        yield return SceneManager.LoadSceneAsync("Assets/com.esdrascaleb.laundryndishes/Examples/Scenes/Breakout.unity");
        yield return null;

        // Locate the Ball GameObject and its Ball component
        GameObject ballObject = GameObject.Find("Ball");
        Assert.IsNotNull(ballObject, "Ball GameObject was not found in the Breakout scene.");

        Ball ball = ballObject.GetComponent<Ball>();
        Assert.IsNotNull(ball, "Ball component was not found on the Ball GameObject.");

        // Confirm the Rigidbody2D component exists on the GameObject
        Rigidbody2D attachedRb = ballObject.GetComponent<Rigidbody2D>();
        Assert.IsNotNull(attachedRb, "Rigidbody2D component was not found on the Ball GameObject.");

        // Act: Activate the Ball GameObject to trigger Awake
        ballObject.SetActive(true);
        yield return null;

        // Assert: Awake should have assigned the Rigidbody2D reference
        Assert.IsNotNull(ball.rb, "Ball.rb should not be null after Awake.");
        Assert.AreEqual(attachedRb, ball.rb, "Ball.rb should reference the same Rigidbody2D instance attached to the Ball GameObject.");
    }
}
}
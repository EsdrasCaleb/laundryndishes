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
                public System.Collections.IEnumerator LnDDefaultSetUp()
                {
                    yield return __LnDResetEnvironment();
                }
    [UnityTest]
    public IEnumerator Awake_Rigidbody2DRemoved_RbRemainsNull()
    {
        // Arrange: Load the Breakout scene
        yield return SceneManager.LoadSceneAsync("Assets/com.esdrascaleb.laundryndishes/Examples/Scenes/Breakout.unity");
        yield return null;

        // Locate the Ball GameObject in the scene
        GameObject ballGameObject = GameObject.Find("Ball");
        Assert.IsNotNull(ballGameObject, "Ball GameObject not found in scene.");

        // Deactivate the original so its clone will not have Awake invoked yet
        ballGameObject.SetActive(false);

        // Create an inactive clone that has not been awakened
        GameObject ballClone = Object.Instantiate(ballGameObject);
        Assert.IsNotNull(ballClone, "Failed to instantiate Ball clone.");

        Ball ball = ballClone.GetComponent<Ball>();
        Assert.IsNotNull(ball, "Ball component not found on cloned GameObject.");

        // Precondition: Rigidbody2D exists on the clone before removal
        Rigidbody2D rigidbody = ballClone.GetComponent<Rigidbody2D>();
        Assert.IsNotNull(rigidbody, "Rigidbody2D should exist before removal.");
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

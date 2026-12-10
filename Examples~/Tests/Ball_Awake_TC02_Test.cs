namespace LnDTests.Ball_Awake_TC02_Test
{
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEditor;
using System.Collections;

public class BallTest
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
    private const string ScenePath = "Assets/com.esdrascaleb.laundryndishes/Examples/Scenes/Breakout.unity";

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        yield return SceneManager.UnloadSceneAsync(ScenePath);
        yield return null;
    }

    [UnityTest]
    public IEnumerator Awake_AssignsRigidbody2D_WhenBallPrefabInstantiated()
    {
        // Arrange: Load the Breakout scene
        yield return SceneManager.LoadSceneAsync(ScenePath);
        yield return null;

        // Ensure no Ball instance exists in the scene before instantiation
        GameObject existingBall = GameObject.Find("Ball");
        if (existingBall != null)
        {
            Object.Destroy(existingBall);
            yield return null;
        }

        // Locate the Ball prefab in project assets
        string[] guids = AssetDatabase.FindAssets("t:Prefab Ball");
        Assert.GreaterOrEqual(guids.Length, 1, "Ball prefab not found in project assets.");
        string prefabPath = AssetDatabase.GUIDToAssetPath(guids[0]);
        GameObject ballPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        Assert.IsNotNull(ballPrefab, "Failed to load Ball prefab.");

        // Act: Instantiate the prefab to trigger Awake automatically
        GameObject ballInstance = Object.Instantiate(ballPrefab);
        yield return null;

        // Assert: Awake assigned the Rigidbody2D reference
        Ball ball = ballInstance.GetComponent<Ball>();
        Assert.IsNotNull(ball, "Ball component missing on instantiated prefab.");
        Assert.IsNotNull(ball.rb, "Ball.rb should not be null after Awake.");
        Assert.AreEqual(ballInstance.GetComponent<Rigidbody2D>(), ball.rb, "Ball.rb should reference the Rigidbody2D on the instantiated GameObject.");

        // Cleanup
        Object.Destroy(ballInstance);
    }
}
}
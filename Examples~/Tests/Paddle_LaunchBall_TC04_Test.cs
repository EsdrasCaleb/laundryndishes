namespace LnDTests.Paddle_LaunchBall_TC04_Test
{
using NUnit.Framework;
using UnityEngine;
using System;

public class PaddleTests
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
    public void LaunchBall_BallWithNullRigidbody_ThrowsNullReferenceException()
    {
        var paddleGO = new GameObject();
        var paddle = paddleGO.AddComponent<Paddle>();

        var ballGO = new GameObject();
        var ball = ballGO.AddComponent<Ball>(); // ball.rb is null
        ball.initialSpeed = 5f;
        paddle.ball = ball;

        Assert.Throws<NullReferenceException>(() => paddle.LaunchBall());

        GameObject.DestroyImmediate(paddleGO);
        GameObject.DestroyImmediate(ballGO);
    }
}
}
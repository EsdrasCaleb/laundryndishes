namespace LnDTests.Paddle_LaunchBall_TC01_Test
{
using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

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
    [UnityTest]
    public IEnumerator LaunchBall_BallAssignedButRbNull_ThrowsNullReferenceException()
    {
        GameObject paddleGO = new GameObject("Paddle");
        Paddle paddle = paddleGO.AddComponent<Paddle>();

        GameObject ballGO = new GameObject("Ball");
        Ball ball = ballGO.AddComponent<Ball>();
        // Do NOT assign ball.rb

        ball.initialSpeed = 10f;
        ball.isStoped = true;
        paddle.ball = ball;

        Assert.Throws<NullReferenceException>(() => paddle.LaunchBall());

        GameObject.DestroyImmediate(paddleGO);
        GameObject.DestroyImmediate(ballGO);
        yield return null;
    }
}
}
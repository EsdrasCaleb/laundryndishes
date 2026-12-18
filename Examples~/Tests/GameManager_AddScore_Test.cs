namespace LnDTests.GameManager_AddScore_Test
{
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using TMPro;
using System.Collections;

public class GameManagerTests
{

                [UnityEngine.TestTools.UnitySetUp]
                public System.Collections.IEnumerator LnDDefaultSetUp()
                {
                    yield return __LnDResetEnvironment();
                }
    [UnityTest]
    public IEnumerator AddScore_PositivePoints_IncreasesScoreAndUpdatesUI()
    {
        // Arrange
        GameObject go = new GameObject();
        GameManager gm = go.AddComponent<GameManager>();
        gm.livesText = go.AddComponent<TextMeshProUGUI>();
        gm.scoreText = go.AddComponent<TextMeshProUGUI>();
        gm.currentScore = 0;

        yield return null;

        // Act
        gm.AddScore(50);

        // Assert
        Assert.AreEqual(50, gm.currentScore);
        Assert.AreEqual("Score: 50", gm.scoreText.text);
    }

    [UnityTest]
    public IEnumerator AddScore_ZeroPoints_ScoreUnchanged()
    {
        // Arrange
        GameObject go = new GameObject();
        GameManager gm = go.AddComponent<GameManager>();
        gm.livesText = go.AddComponent<TextMeshProUGUI>();
        gm.scoreText = go.AddComponent<TextMeshProUGUI>();
        gm.currentScore = 10;

        yield return null;

        // Act
        gm.AddScore(0);

        // Assert
        Assert.AreEqual(10, gm.currentScore);
    }

    [UnityTest]
    public IEnumerator AddScore_NegativePoints_DecreasesScore()
    {
        // Arrange
        GameObject go = new GameObject();
        GameManager gm = go.AddComponent<GameManager>();
        gm.livesText = go.AddComponent<TextMeshProUGUI>();
        gm.scoreText = go.AddComponent<TextMeshProUGUI>();
        gm.currentScore = 10;

        yield return null;

        // Act
        gm.AddScore(-5);

        // Assert
        Assert.AreEqual(5, gm.currentScore);
    }

    [UnityTest]
    public IEnumerator AddScore_MultipleCalls_AccumulatesScore()
    {
        // Arrange
        GameObject go = new GameObject();
        GameManager gm = go.AddComponent<GameManager>();
        gm.livesText = go.AddComponent<TextMeshProUGUI>();
        gm.scoreText = go.AddComponent<TextMeshProUGUI>();
        gm.currentScore = 0;

        yield return null;

        // Act
        gm.AddScore(20);
        gm.AddScore(30);

        // Assert
        Assert.AreEqual(50, gm.currentScore);
    }

                [UnityEngine.TestTools.UnityTearDown]
                public System.Collections.IEnumerator LnDDefaultTearDown()
                {
                    yield return __LnDResetEnvironment();
                }

                private System.Collections.IEnumerator __LnDResetEnvironment()
                {
                    UnityEngine.SceneManagement.SceneManager.SetActiveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());

                    yield return null;
                }
}
}

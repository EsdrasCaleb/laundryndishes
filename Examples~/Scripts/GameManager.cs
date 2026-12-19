using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;
namespace LnDExamples
{
    public class GameManager : MonoBehaviour
    {
        public int lives = 3;
        public int currentScore = 0;
        public TMP_Text livesText;
        public TMP_Text scoreText;
        public int bricksPerLevel = 5;
        public GameObject brickPrefab;
        public BrickSpawnerConfig spawnerConfig;
        public float brickWidth = 1.5f;  // Largura do brick (ajuste no Inspector)
        public float brickHeight = 0.5f; // Altura do brick (ajuste no Inspector)
        public float padding = 0.05f;     // Espaço mínimo entre bricks
        public Vector2 minMaxX = new Vector2(-7f, 7f);
        public Vector2 minMaxY = new Vector2(2f, 6f);
        public GameObject nextLevelPanel;
        public Paddle paddle;

        private int bricksRemaining;
        private List<GameObject> activeBricks = new List<GameObject>();

        void Start()
        {
            SetupLevel();
            UpdateUI();
        }

        void SetupLevel()
        {
            foreach (GameObject brick in activeBricks)
            {
                Destroy(brick);
            }
            activeBricks.Clear();

            bricksRemaining = 0;

            // Utiliza a classe C# pura para calcular as posições
            List<Vector2> availablePositions = BrickGridCalculator.CalculateAvailablePositions(
                minMaxX, minMaxY, brickWidth, brickHeight, padding
            );

            System.Random rng = new System.Random();
            for (int i = 0; i < bricksPerLevel && availablePositions.Count > 0; i++)
            {
                int index = rng.Next(availablePositions.Count);
                Vector2 pos = availablePositions[index];
                availablePositions.RemoveAt(index);

                GameObject brickObj = Instantiate(brickPrefab, pos, Quaternion.identity);
                Brick brickScript = brickObj.GetComponent<Brick>();

                BrickData selectedData = spawnerConfig.defaultBrick;

                if (spawnerConfig.rareBricks != null && spawnerConfig.rareBricks.Count > 0)
                {
                    foreach (var rare in spawnerConfig.rareBricks)
                    {
                        if (Random.value <= rare.spawnChance)
                        {
                            selectedData = rare.brick;
                            break;
                        }
                    }
                }

                brickScript.Initiate(selectedData, this);
                activeBricks.Add(brickObj);
                bricksRemaining++;
            }
        }

        void UpdateUI()
        {
            livesText.text = "Lives: " + lives;
            scoreText.text = "Score: " + currentScore;
        }

        public void BrickDestroyed()
        {
            bricksRemaining--;
            UpdateUI();
            if (bricksRemaining <= 0)
            {
                NextLevel();
            }
        }

        public void AddScore(int points)
        {
            Debug.Log("Add score" + points);
            currentScore += points;
            UpdateUI();
        }

        public void LoseLife()
        {
            lives--;
            UpdateUI();
            if (lives <= 0)
            {
                GameOver();
            }
            else
            {
                paddle.ResetBall();
            }
        }

        void NextLevel()
        {
            //Time.timeScale = 0;
            //nextLevelPanel.SetActive(true);
            bricksPerLevel++;
            SetupLevel();
            paddle.ResetBall();
        }

        void GameOver()
        {
            lives = 2;
            currentScore = 0;
            bricksPerLevel = 5;
            SetupLevel();
            paddle.ResetBall();
            UpdateUI();
        }

        public void ResumeGame()
        {
            Time.timeScale = 1;
            nextLevelPanel.SetActive(false);
            SetupLevel();
            paddle.ResetBall();
            UpdateUI();
        }
    }
}

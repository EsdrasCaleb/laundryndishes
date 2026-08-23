namespace LnDTests.BrickCalculator_CalculateAvailablePositions_Test
{
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public class BrickGridCalculatorTests
{
    [Test]
    public void CalculateAvailablePositions_WithValidParameters_ReturnsCorrectPositions()
    {
        // Arrange
        Vector2 minMaxX = new Vector2(0f, 10f);
        Vector2 minMaxY = new Vector2(0f, 10f);
        float brickWidth = 2f;
        float brickHeight = 2f;
        float padding = 1f;

        // Act
        List<Vector2> positions = BrickGridCalculator.CalculateAvailablePositions(minMaxX, minMaxY, brickWidth, brickHeight, padding);

        // Assert
        Assert.AreEqual(9, positions.Count);

        // Verify the positions are correctly calculated
        float expectedX = minMaxX.x + (brickWidth + padding) / 2f;
        float expectedY = minMaxY.x + (brickHeight + padding) / 2f;

        for (int row = 0; row < 3; row++)
        {
            for (int col = 0; col < 3; col++)
            {
                Vector2 expectedPosition = new Vector2(
                    expectedX + col * (brickWidth + padding),
                    expectedY + row * (brickHeight + padding)
                );
                Assert.Contains(expectedPosition, positions);
            }
        }
    }

    [Test]
    public void CalculateAvailablePositions_WithZeroPadding_ReturnsCorrectPositions()
    {
        // Arrange
        Vector2 minMaxX = new Vector2(0f, 10f);
        Vector2 minMaxY = new Vector2(0f, 10f);
        float brickWidth = 2f;
        float brickHeight = 2f;
        float padding = 0f;

        // Act
        List<Vector2> positions = BrickGridCalculator.CalculateAvailablePositions(minMaxX, minMaxY, brickWidth, brickHeight, padding);

        // Assert
        Assert.AreEqual(25, positions.Count);

        // Verify the positions are correctly calculated
        float expectedX = minMaxX.x + brickWidth / 2f;
        float expectedY = minMaxY.x + brickHeight / 2f;

        for (int row = 0; row < 5; row++)
        {
            for (int col = 0; col < 5; col++)
            {
                Vector2 expectedPosition = new Vector2(
                    expectedX + col * brickWidth,
                    expectedY + row * brickHeight
                );
                Assert.Contains(expectedPosition, positions);
            }
        }
    }

    [Test]
    public void CalculateAvailablePositions_WithLargeBrickSize_ReturnsSinglePosition()
    {
        // Arrange
        Vector2 minMaxX = new Vector2(0f, 10f);
        Vector2 minMaxY = new Vector2(0f, 10f);
        float brickWidth = 10f;
        float brickHeight = 10f;
        float padding = 1f;

        // Act
        List<Vector2> positions = BrickGridCalculator.CalculateAvailablePositions(minMaxX, minMaxY, brickWidth, brickHeight, padding);

        // Assert
        Assert.AreEqual(1, positions.Count);

        // Verify the single position is correctly calculated
        Vector2 expectedPosition = new Vector2(
            minMaxX.x + (brickWidth + padding) / 2f,
            minMaxY.x + (brickHeight + padding) / 2f
        );
        Assert.AreEqual(expectedPosition, positions[0]);
    }

    [Test]
    public void CalculateAvailablePositions_WithNegativeDimensions_ReturnsEmptyList()
    {
        // Arrange
        Vector2 minMaxX = new Vector2(10f, 0f); // Negative width
        Vector2 minMaxY = new Vector2(0f, 10f);
        float brickWidth = 2f;
        float brickHeight = 2f;
        float padding = 1f;

        // Act
        List<Vector2> positions = BrickGridCalculator.CalculateAvailablePositions(minMaxX, minMaxY, brickWidth, brickHeight, padding);

        // Assert
        Assert.IsEmpty(positions);
    }
}
}
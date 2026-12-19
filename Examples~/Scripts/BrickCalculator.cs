using System.Collections.Generic;
using UnityEngine;
namespace LnDExamples
{
    public static class BrickGridCalculator
    {
        public static List<Vector2> CalculateAvailablePositions(
            Vector2 minMaxX,
            Vector2 minMaxY,
            float brickWidth,
            float brickHeight,
            float padding)
        {
            var positions = new List<Vector2>();

            float areaWidth = minMaxX.y - minMaxX.x;
            float areaHeight = minMaxY.y - minMaxY.x;

            int cols = Mathf.Max(1, Mathf.FloorToInt(areaWidth / (brickWidth + padding)));
            int rows = Mathf.Max(1, Mathf.FloorToInt(areaHeight / (brickHeight + padding)));

            for (int row = 0; row < rows; row++)
            {
                for (int col = 0; col < cols; col++)
                {
                    Vector2 pos = new Vector2(
                        minMaxX.x + col * (brickWidth + padding) + (brickWidth + padding) / 2f,
                        minMaxY.x + row * (brickHeight + padding) + (brickHeight + padding) / 2f
                    );
                    positions.Add(pos);
                }
            }

            return positions;
        }
    }
}

using System;
using System.Collections.Generic;

namespace LaundryNDishes.Core
{
    [Serializable]
    public class TestScenarioItem
    {
        public string id;
        public string title;
        public string category;
        public List<string> preconditions;
        public List<string> actions;
        public List<string> expected_outcome;
    }

    // Wrapper required by Unity's native JsonUtility,
    // which does not directly parse root-level JSON arrays.
    [Serializable]
    public class TestScenarioListWrapper
    {
        public List<TestScenarioItem> testCases;
    }
}
using System;
using System.Collections.Generic;

namespace LaundryNDishes.Core
{
    [Serializable]
    public class TestReviewResponse
    {
        public string status;
        public List<string> refinements;
    }
}
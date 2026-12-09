using System;
using System.Collections.Generic;
using System.Text;

namespace LaundryNDishes.Core
{
    [Serializable]
    public class TestCaseResponse
    {
        public List<TestCaseData> testCases;
    }

    [Serializable]
    public class TestCaseData
    {
        public string id;
        public string title;
        public string category;
        public List<string> preconditions = new List<string>();
        public List<string> actions = new List<string>();
        public List<string> expected_outcome = new List<string>();

        public bool HasContent =>
            !string.IsNullOrWhiteSpace(id) ||
            !string.IsNullOrWhiteSpace(title) ||
            !string.IsNullOrWhiteSpace(category) ||
            HasNonEmptyItem(preconditions) ||
            HasNonEmptyItem(actions) ||
            HasNonEmptyItem(expected_outcome);

        public string GetDisplayTitle()
        {
            string idPart = string.IsNullOrWhiteSpace(id) ? string.Empty : $"[{id.Trim()}] ";
            string titlePart = string.IsNullOrWhiteSpace(title) ? string.Empty : title.Trim();
            string catPart = string.IsNullOrWhiteSpace(category) ? string.Empty : $" ({category.Trim()})";

            string combined = $"{idPart}{titlePart}{catPart}".Trim();
            return string.IsNullOrWhiteSpace(combined) ? "(Sem título)" : combined;
        }

        public string GetKey()
        {
            if (!HasContent) return null;

            bool hasId = !string.IsNullOrWhiteSpace(id);
            bool hasTitle = !string.IsNullOrWhiteSpace(title);

            if (hasId && hasTitle) return $"[{id.Trim()}] {title.Trim()}";
            if (hasId) return id.Trim();
            if (hasTitle) return title.Trim();

            return ToString();
        }

        public bool Matches(TestCaseData other)
        {
            bool otherHasContent = other != null && other.HasContent;
            if (!HasContent && !otherHasContent) return true;
            if (HasContent != otherHasContent) return false;

            return string.Equals(GetKey(), other.GetKey(), StringComparison.OrdinalIgnoreCase);
        }

        public TestCaseData Clone()
        {
            return new TestCaseData
            {
                id = id,
                title = title,
                category = category,
                preconditions = preconditions != null ? new List<string>(preconditions) : new List<string>(),
                actions = actions != null ? new List<string>(actions) : new List<string>(),
                expected_outcome = expected_outcome != null ? new List<string>(expected_outcome) : new List<string>()
            };
        }

        public override string ToString()
        {
            var sb = new StringBuilder();
            var categoriaFormatada = string.IsNullOrWhiteSpace(category) ? string.Empty : $" ({category})";
            var linha = $"{title}{categoriaFormatada}".Trim();

            if (!string.IsNullOrWhiteSpace(linha))
            {
                sb.AppendLine(linha);
            }

            if (preconditions != null && preconditions.Count > 0)
                sb.AppendLine("Preconditions: " + string.Join("; ", preconditions));
            if (actions != null && actions.Count > 0)
                sb.AppendLine("Actions: " + string.Join("; ", actions));
            if (expected_outcome != null && expected_outcome.Count > 0)
                sb.AppendLine("Expected Outcome: " + string.Join("; ", expected_outcome));

            return sb.ToString().Trim();
        }

        private static bool HasNonEmptyItem(List<string> list)
        {
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(list[i])) return true;
            }
            return false;
        }
    }
}
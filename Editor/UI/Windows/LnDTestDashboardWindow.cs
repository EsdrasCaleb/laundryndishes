using System;
using System.Collections.Generic;
using System.Linq;
using LaundryNDishes.Core;
using UnityEditor;
using UnityEngine;

namespace LaundryNDishes.UI
{
    public class LnDTestDashboardWindow : EditorWindow
    {
        private sealed class TestRow
        {
            public ClassTestGroup ClassGroup;
            public MethodTestGroup MethodGroup;
            public GeneratedTestData Test;
            public string SutName;
            public string ScriptPath;
            public string Context;
            public int PassedCount;
            public int TotalCount;
            public SingleTestStatus Status;
        }

        private static readonly string[] QuickFilters = { "All", "Outdated", "Failed" };
        private static readonly string[] ModeFilters = { "All Modes", "EditMode", "PlayMode" };

        private Vector2 _tableScroll;
        private Vector2 _headerScroll;
        private string _search = string.Empty;
        private int _quickFilter;
        private int _modeFilter;
        private string _statusMessage;

        [MenuItem("Window/LnD Test Generation/Test Dashboard", false, 10)]
        public static void ShowWindow()
        {
            var window = GetWindow<LnDTestDashboardWindow>("LnD Test Dashboard");
            window.minSize = new Vector2(980, 450);
            window.Show();
        }

        [MenuItem("Window/LnD Test Generation/Locate Active Test Database", false, 30)]
        private static void LocateActiveDatabase()
        {
            var database = ResolveDatabase();
            if (database == null)
            {
                LnDLog.LogWarning("[LnD] No active test database is available to locate.");
                EditorUtility.DisplayDialog("LnD Test Generation", "No active test database is available to locate.", "OK");
                return;
            }

            Selection.activeObject = database;
            EditorGUIUtility.PingObject(database);
        }

        [MenuItem("Window/LnD Test Generation/Settings", false, 50)]
        private static void OpenSettings()
        {
            SettingsService.OpenProjectSettings("Project/LnD Test Generation");
        }

        private void OnGUI()
        {
            var database = ResolveDatabase();

            DrawDatabaseToolbar(database);
            EditorGUILayout.Space(4);
            DrawFiltersAndBatchActions(database);
            EditorGUILayout.Space(4);

            if (database == null)
            {
                EditorGUILayout.HelpBox("No active test database is available.", MessageType.Warning);
            }
            else
            {
                DrawTable(GetFilteredRows(database));
            }

            if (!string.IsNullOrEmpty(_statusMessage))
            {
                EditorGUILayout.HelpBox(_statusMessage, MessageType.Info);
            }
        }

        private void DrawDatabaseToolbar(TestDatabase database)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            EditorGUI.BeginDisabledGroup(true);
            EditorGUILayout.ObjectField("Active Test Database", database, typeof(TestDatabase), false);
            EditorGUI.EndDisabledGroup();

            using (new EditorGUI.DisabledScope(database == null))
            {
                if (GUILayout.Button("Locate", GUILayout.Width(62)))
                    LocateDatabase(database);
            }

            if (GUILayout.Button("Settings", GUILayout.Width(72)))
                SettingsService.OpenProjectSettings("Project/LnD Test Generation");
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(database == null || !MethodTestGroupActions.CanRunActions))
            {
                if (GUILayout.Button("Run All Tests", GUILayout.Height(26)))
                {
                    _statusMessage = "Running EditMode and PlayMode test batches...";
                    _ = MethodTestGroupActions.RunTestsAsync(database, database.GetAllGeneratedTestData(), OnOperationCompleted);
                }
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        private void DrawFiltersAndBatchActions(TestDatabase database)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            _search = EditorGUILayout.TextField(_search, EditorStyles.toolbarTextField, GUILayout.ExpandWidth(true));
            _quickFilter = GUILayout.Toolbar(_quickFilter, QuickFilters, GUILayout.Width(240));
            _modeFilter = GUILayout.Toolbar(_modeFilter, ModeFilters, GUILayout.Width(300));
            EditorGUILayout.EndHorizontal();

            var visibleRows = database != null ? GetFilteredRows(database) : new List<TestRow>();
            var visibleTests = visibleRows.Select(r => r.Test).Where(t => t != null).Distinct().ToList();

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField($"{visibleRows.Count} test script(s) shown", EditorStyles.miniLabel);
            GUILayout.FlexibleSpace();

            using (new EditorGUI.DisabledScope(visibleTests.Count == 0 || !MethodTestGroupActions.CanRunActions))
            {
                if (GUILayout.Button(new GUIContent("Run Visible", "Runs EditMode and PlayMode batches for the currently visible test scripts.")))
                {
                    _statusMessage = $"Running {visibleTests.Count} visible test script(s)...";
                    _ = MethodTestGroupActions.RunTestsAsync(database, visibleTests, OnOperationCompleted);
                }
            }

            using (new EditorGUI.DisabledScope(visibleRows.Count == 0 || !MethodTestGroupActions.CanRunActions))
            {
                if (GUILayout.Button(new GUIContent("Delete Outdated & Failed", "Applies to the currently visible test scripts.")))
                    DeleteOutdatedAndFailed(database, visibleRows);
                if (GUILayout.Button(new GUIContent("Delete Failed Tests", "Applies to the currently visible failed test scripts.")))
                    DeleteFailedTests(database, visibleRows);
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.EndVertical();
        }

        private void DrawTable(List<TestRow> rows)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.ExpandHeight(true), GUILayout.ExpandWidth(true));

            // Cabeçalho fixo no topo da tabela
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar, GUILayout.ExpandWidth(true));
            HeaderFlex("SUT (Class.Method)", 180);
            HeaderFlex("Test Script", 140);
            HeaderFixed("Mode", 58);
            HeaderFlex("Context (Scene / Prefab / Object)", 180);
            HeaderFixed("Status", 105);
            HeaderFixed("Outdated", 74);
            HeaderFixed("Actions", 116);
            EditorGUILayout.EndHorizontal();

            _tableScroll = EditorGUILayout.BeginScrollView(
                _tableScroll,
                false,
                true,
                GUILayout.ExpandWidth(true),
                GUILayout.ExpandHeight(true));

            foreach (var row in rows)
                DrawRow(row);

            if (rows.Count == 0)
                EditorGUILayout.HelpBox("No generated tests match the current filters.", MessageType.Info);

            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }

        private void DrawRow(TestRow row)
        {
            EditorGUILayout.BeginHorizontal("box", GUILayout.ExpandWidth(true));

            GUILayout.Label(new GUIContent(row.SutName, row.SutName),
                GUILayout.MinWidth(180), GUILayout.ExpandWidth(true));

            string scriptLabel = string.IsNullOrEmpty(row.ScriptPath)
                ? "Missing script"
                : System.IO.Path.GetFileNameWithoutExtension(row.ScriptPath);
            if (GUILayout.Button(new GUIContent(scriptLabel, row.ScriptPath), EditorStyles.linkLabel,
                GUILayout.MinWidth(140), GUILayout.ExpandWidth(true)))
                LocateTestScript(row.Test, row.ScriptPath);

            GUILayout.Label(row.Test.IsEditMode ? "Edit" : "Play", GUILayout.Width(58));

            GUILayout.Label(new GUIContent(row.Context, row.Context), EditorStyles.miniLabel,
                GUILayout.MinWidth(180), GUILayout.ExpandWidth(true), GUILayout.Height(EditorGUIUtility.singleLineHeight));

            Color previousColor = GUI.contentColor;
            GUI.contentColor = GetStatusColor(row.Status);
            string statusText = row.TotalCount == 0
                ? "Unknown (0/0)"
                : $"{row.PassedCount}/{row.TotalCount} {row.Status}";
            GUILayout.Label(statusText, GUILayout.Width(105));
            GUI.contentColor = previousColor;

            GUI.contentColor = row.MethodGroup.IsPossiblyOutdated ? new Color(1f, 0.72f, 0.2f) : Color.gray;
            GUILayout.Label(row.MethodGroup.IsPossiblyOutdated ? "OUTDATED" : "—", GUILayout.Width(74));
            GUI.contentColor = previousColor;

            DrawRowActions(row);
            EditorGUILayout.EndHorizontal();
        }

        private void DrawRowActions(TestRow row)
        {
            var db = ResolveDatabase();
            EditorGUILayout.BeginHorizontal(GUILayout.Width(116));
            using (new EditorGUI.DisabledScope(!MethodTestGroupActions.CanRunActions || db == null))
            {
                if (GUILayout.Button("Run", GUILayout.Width(48)))
                {
                    _statusMessage = $"Running {row.SutName}...";
                    _ = MethodTestGroupActions.RunTestsAsync(db, new[] { row.Test }, OnOperationCompleted);
                }

                if (GUILayout.Button("Delete", GUILayout.Width(58)))
                {
                    if (EditorUtility.DisplayDialog("Delete Generated Test", $"Delete '{row.ScriptPath}'?", "Delete", "Cancel"))
                        MethodTestGroupActions.DeleteTests(db, row.ClassGroup, row.MethodGroup,
                            new[] { row.Test }, OnOperationCompleted);
                }
            }
            EditorGUILayout.EndHorizontal();
        }

        private void DeleteOutdatedAndFailed(TestDatabase database, List<TestRow> rows)
        {
            var requests = rows
                .Where(row => row.MethodGroup.IsPossiblyOutdated || row.Test.HasAnyFailure)
                .GroupBy(row => new { row.ClassGroup, row.MethodGroup })
                .Select(group => new MethodTestGroupActions.DeletionRequest
                {
                    ClassGroup = group.Key.ClassGroup,
                    MethodGroup = group.Key.MethodGroup,
                    Tests = group.Any(row => row.MethodGroup.IsPossiblyOutdated)
                        ? group.Select(row => row.Test).Distinct().ToList()
                        : group.Where(row => row.Test.HasAnyFailure).Select(row => row.Test).Distinct().ToList()
                })
                .ToList();

            int count = requests.Sum(request => request.Tests.Count);
            if (count == 0)
            {
                _statusMessage = "No visible outdated or failed tests to delete.";
                return;
            }

            if (!EditorUtility.DisplayDialog(
                "Delete Outdated & Failed Tests",
                $"Delete {count} visible outdated/failed test script(s)?",
                "Delete",
                "Cancel"))
                return;

            _statusMessage = "Deleting selected tests...";
            MethodTestGroupActions.DeleteTests(database, requests, OnOperationCompleted);
        }

        private void DeleteFailedTests(TestDatabase database, List<TestRow> rows)
        {
            var requests = rows.Where(row => row.Test.HasAnyFailure)
                .GroupBy(row => new { row.ClassGroup, row.MethodGroup })
                .Select(group => new MethodTestGroupActions.DeletionRequest
                {
                    ClassGroup = group.Key.ClassGroup,
                    MethodGroup = group.Key.MethodGroup,
                    Tests = group.Select(row => row.Test).Distinct().ToList()
                })
                .ToList();
            int count = requests.Sum(request => request.Tests.Count);
            if (count == 0)
            {
                _statusMessage = "No visible failed tests to delete.";
                return;
            }

            if (!EditorUtility.DisplayDialog("Delete Failed Tests", $"Delete {count} visible failed test script(s)?", "Delete", "Cancel"))
                return;

            _statusMessage = "Deleting failed tests...";
            MethodTestGroupActions.DeleteTests(database, requests, OnOperationCompleted);
        }

        private List<TestRow> GetFilteredRows(TestDatabase database)
        {
            var rows = new List<TestRow>();
            if (database == null) return rows;

            foreach (var entry in database.GetAllGeneratedTestEntries())
            {
                var row = CreateRow(database, entry.ClassGroup, entry.MethodGroup, entry.Test);
                if (!MatchesFilters(row)) continue;
                rows.Add(row);
            }

            return rows;
        }

        private TestRow CreateRow(TestDatabase database, ClassTestGroup classGroup, MethodTestGroup methodGroup, GeneratedTestData test)
        {
            var individualTests = test.IndividualTests ?? new List<IndividualTestResult>();
            int passedCount = individualTests.Count(result => result != null && result.Status == SingleTestStatus.Passed);
            bool hasFailure = individualTests.Any(result => result != null && result.Status == SingleTestStatus.Failed);
            bool allPassed = individualTests.Count > 0 && individualTests.All(result => result != null && result.Status == SingleTestStatus.Passed);
            SingleTestStatus status = hasFailure
                ? SingleTestStatus.Failed
                : allPassed ? SingleTestStatus.Passed : SingleTestStatus.Unknown;

            var contextParts = new List<string>();
            if (test.relatedScene != null) contextParts.Add($"Scene: {test.relatedScene.name}");
            if (test.relatedPrefab != null) contextParts.Add($"Prefab: {test.relatedPrefab.name}");
            string objectName = test.relatedObject.ObjectName;
            if (!string.IsNullOrEmpty(objectName)) contextParts.Add($"Object: {objectName}");

            string scriptPath = database.TryGetTestAssetPath(test, out string assetPath) ? assetPath : string.Empty;

            return new TestRow
            {
                ClassGroup = classGroup,
                MethodGroup = methodGroup,
                Test = test,
                SutName = $"{classGroup.ClassName}.{methodGroup.MethodName}",
                ScriptPath = scriptPath,
                Context = contextParts.Count == 0 ? "—" : string.Join(" / ", contextParts),
                PassedCount = passedCount,
                TotalCount = individualTests.Count,
                Status = status
            };
        }

        private bool MatchesFilters(TestRow row)
        {
            if (_quickFilter == 1 && !row.MethodGroup.IsPossiblyOutdated) return false;
            if (_quickFilter == 2 && !row.Test.HasAnyFailure) return false;
            if (_modeFilter == 1 && !row.Test.IsEditMode) return false;
            if (_modeFilter == 2 && row.Test.IsEditMode) return false;
            if (string.IsNullOrWhiteSpace(_search)) return true;

            string search = _search.Trim();
            return row.SutName.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                   System.IO.Path.GetFileName(row.ScriptPath ?? string.Empty).IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                   row.Context.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void OnOperationCompleted()
        {
            var db = ResolveDatabase();
            if (db != null)
            {
                EditorUtility.SetDirty(db);
            }

            _statusMessage = "Operation completed.";
            Repaint();
            EditorApplication.delayCall += () =>
            {
                AssetDatabase.Refresh();
                Repaint();
            };
        }

        private static Color GetStatusColor(SingleTestStatus status)
        {
            switch (status)
            {
                case SingleTestStatus.Passed: return new Color(0.35f, 0.85f, 0.45f);
                case SingleTestStatus.Failed: return new Color(1f, 0.35f, 0.3f);
                default: return new Color(1f, 0.78f, 0.3f);
            }
        }

        private static void HeaderFlex(string title, float minWidth)
        {
            GUILayout.Label(title, EditorStyles.boldLabel, GUILayout.MinWidth(minWidth), GUILayout.ExpandWidth(true));
        }

        private static void HeaderFixed(string title, float width)
        {
            GUILayout.Label(title, EditorStyles.boldLabel, GUILayout.Width(width));
        }

        private static void LocateDatabase(TestDatabase database)
        {
            if (database == null) return;
            Selection.activeObject = database;
            EditorGUIUtility.PingObject(database);
        }

        private static TestDatabase ResolveDatabase()
        {
            var config = LnDConfig.instance;
            return config != null && config.ActiveDatabase != null
                ? config.ActiveDatabase
                : TestDatabase.Instance;
        }

        private static void LocateTestScript(GeneratedTestData test, string scriptPath)
        {
            UnityEngine.Object script = test.GeneratedTestScript;
            if (script == null && !string.IsNullOrEmpty(scriptPath))
                script = AssetDatabase.LoadAssetAtPath<MonoScript>(scriptPath);
            if (script == null) return;

            Selection.activeObject = script;
            EditorGUIUtility.PingObject(script);
            if (Event.current != null && Event.current.clickCount > 1)
                AssetDatabase.OpenAsset(script);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using LaundryNDishes.Core;
using UnityEditor;

namespace LaundryNDishes.UI
{
    internal static class MethodTestGroupActions
    {
        public sealed class DeletionRequest
        {
            public ClassTestGroup ClassGroup;
            public MethodTestGroup MethodGroup;
            public List<GeneratedTestData> Tests;
        }

        public static bool IsBusy { get; private set; }
        public static bool CanRunActions => !IsBusy && !EditorApplication.isCompiling && !EditorApplication.isPlaying;

        public static async Task RunTestsAsync(
            TestDatabase database,
            IEnumerable<GeneratedTestData> generatedTests,
            Action completed = null)
        {
            var tests = generatedTests?.Where(test => test != null).Distinct().ToList() ?? new List<GeneratedTestData>();
            if (database == null || tests.Count == 0 || !TryBeginOperation()) return;

            try
            {
                await new TestExecutor().RunGeneratedTestsAsync(tests);
            }
            catch (Exception ex)
            {
                LnDLog.LogException(ex);
            }
            finally
            {
                IsBusy = false;
                completed?.Invoke();
            }
        }

        public static void DeleteTests(
            TestDatabase database,
            ClassTestGroup classGroup,
            MethodTestGroup methodGroup,
            IEnumerable<GeneratedTestData> generatedTests,
            Action completed = null)
        {
            DeleteTests(database, new[]
            {
                new DeletionRequest
                {
                    ClassGroup = classGroup,
                    MethodGroup = methodGroup,
                    Tests = generatedTests?.Where(test => test != null).Distinct().ToList() ?? new List<GeneratedTestData>()
                }
            }, completed);
        }

        public static void DeleteTests(
            TestDatabase database,
            IEnumerable<DeletionRequest> deletionRequests,
            Action completed = null)
        {
            var requests = deletionRequests?.Where(request => request?.ClassGroup?.TargetScript != null &&
                                                               request.MethodGroup != null &&
                                                               request.Tests != null)
                .Select(request => new DeletionRequest
                {
                    ClassGroup = request.ClassGroup,
                    MethodGroup = request.MethodGroup,
                    Tests = request.Tests.Where(test => test != null).Distinct().ToList()
                })
                .Where(request => request.Tests.Count > 0)
                .ToList() ?? new List<DeletionRequest>();
            if (database == null || requests.Count == 0 || !TryBeginOperation())
                return;

            try
            {
                database.DeleteGeneratedTestAssets(requests.SelectMany(request => request.Tests));
            }
            catch (Exception ex)
            {
                LnDLog.LogException(ex);
            }
            finally
            {
                IsBusy = false;
                completed?.Invoke();
            }
        }

        private static bool TryBeginOperation()
        {
            if (!CanRunActions)
            {
                if (EditorApplication.isCompiling || EditorApplication.isPlaying)
                    LnDLog.LogWarning("[LnD] This action is unavailable while Unity is compiling or in Play mode.");
                return false;
            }

            IsBusy = true;
            return true;
        }

    }
}
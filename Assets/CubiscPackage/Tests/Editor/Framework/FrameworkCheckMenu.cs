using UnityEditor;
using UnityEngine;

namespace Cubisc.Framework.Tests
{
    internal static class FrameworkCheckMenu
    {
        [MenuItem("Cubisc/Tests/Framework")]
        private static void RunChecks() => Debug.Log(FrameworkChecks.Run());
    }
}

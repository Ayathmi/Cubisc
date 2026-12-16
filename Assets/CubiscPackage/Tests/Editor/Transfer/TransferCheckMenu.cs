using UnityEditor;
using UnityEngine;

namespace Cubisc.Transfer.Tests
{
    internal static class TransferCheckMenu
    {
        [MenuItem("Cubisc/Tests/Transfer")]
        private static void RunChecks()
        {
            Debug.Log(TransferChecks.Run());
        }
    }
}

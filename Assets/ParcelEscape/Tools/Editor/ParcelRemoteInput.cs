using System;
using System.Reflection;
using UnityEditor;
using UnityEngine.InputSystem;

namespace ParcelEscape.Editor
{
    [InitializeOnLoad]
    internal static class ParcelRemoteInput
    {
        static ParcelRemoteInput()
        {
            EditorApplication.delayCall += Connect;
        }

        private static void Connect()
        {
            const string remoteName = "UnityEditor.Remote.GenericRemote";
            // Input System 1.20 looks in the core editor assembly. Unity 6000.6 moved this API.
            if (typeof(EditorApplication).Assembly.GetType(remoteName)?.GetMethod("AddMessageHandler") != null)
            {
                return;
            }

            var remote = Type.GetType(remoteName + ", UnityEditor.GenericRemoteModule");
            var support = typeof(InputSystem).Assembly.GetType("UnityEngine.InputSystem.UnityRemoteSupport");
            var field = support?.GetField("s_RegisteredNativeHandler", BindingFlags.Static | BindingFlags.NonPublic);
            if (field?.GetValue(null) is Func<IntPtr, bool> handler && remote != null)
            {
                object[] args = { handler };
                remote.GetMethod("RemoveMessageHandler")?.Invoke(null, args);
                remote.GetMethod("AddMessageHandler")?.Invoke(null, args);
            }
        }
    }
}

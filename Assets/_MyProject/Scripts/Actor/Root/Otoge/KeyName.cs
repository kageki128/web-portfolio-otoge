using UnityEngine.InputSystem;

namespace MyProject.Actor
{
    public static class KeyName
    {
        /// <summary>
        /// アクションに割り当てられたキーの表示名。
        /// </summary>
        public static string Of(InputAction action) => action.GetBindingDisplayString(0).ToUpperInvariant();
    }
}

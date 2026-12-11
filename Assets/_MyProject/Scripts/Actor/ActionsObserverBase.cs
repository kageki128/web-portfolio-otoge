using System;
using R3;
using UnityEngine.InputSystem;

namespace MyProject.Actor
{
    public abstract class ActionsObserverBase : IDisposable
    {
        public abstract void Enable();
        public abstract void Disable();

        public virtual void Dispose()
        {
            Disable();
        }

        protected static Observable<InputAction.CallbackContext> ObserveStarted(InputAction action)
        {
            return Observable.FromEvent<InputAction.CallbackContext>(
                h => action.started += h,
                h => action.started -= h);
        }

        protected static Observable<InputAction.CallbackContext> ObservePerformed(InputAction action)
        {
            return Observable.FromEvent<InputAction.CallbackContext>(
                h => action.performed += h,
                h => action.performed -= h);
        }

        protected static Observable<InputAction.CallbackContext> ObserveCanceled(InputAction action)
        {
            return Observable.FromEvent<InputAction.CallbackContext>(
                h => action.canceled += h,
                h => action.canceled -= h);
        }

        /// <summary>
        /// 1DAxisの入力を-1, 0, 1の向きとして読む。
        /// </summary>
        protected static int ReadDirection(InputAction.CallbackContext context)
        {
            return Math.Sign(context.ReadValue<float>());
        }
    }
}

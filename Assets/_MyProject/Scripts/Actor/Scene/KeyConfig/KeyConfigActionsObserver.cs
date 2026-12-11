using R3;

namespace MyProject.Actor
{
    public class KeyConfigActionsObserver : ActionsObserverBase
    {
        public Observable<int> OtogeTypeScrolled;
        public Observable<int> OtogeTypeScrollStarted;
        public Observable<Unit> OtogeTypeScrollCanceled;
        public Observable<Unit> Reset;
        public Observable<Unit> ResetKeyPressed;
        public Observable<Unit> ResetKeyReleased;
        public Observable<Unit> Quit;
        public Observable<Unit> QuitKeyPressed;
        public Observable<Unit> QuitKeyReleased;

        readonly KeyConfigActions.MainActions mainActions;

        public KeyConfigActionsObserver(KeyConfigActions keyConfigActions)
        {
            mainActions = keyConfigActions.Main;

            OtogeTypeScrolled = ObservePerformed(mainActions.ScrollOtogeType)
                .Select(ReadDirection)
                .Where(direction => direction != 0);
            OtogeTypeScrollStarted = ObserveStarted(mainActions.ScrollOtogeType)
                .Select(ReadDirection)
                .Where(direction => direction != 0);
            OtogeTypeScrollCanceled = ObserveCanceled(mainActions.ScrollOtogeType).Select(_ => Unit.Default);
            Reset = ObservePerformed(mainActions.Reset).Select(_ => Unit.Default);
            ResetKeyPressed = ObserveStarted(mainActions.Reset).Select(_ => Unit.Default);
            ResetKeyReleased = ObserveCanceled(mainActions.Reset).Select(_ => Unit.Default);
            Quit = ObservePerformed(mainActions.Quit).Select(_ => Unit.Default);
            QuitKeyPressed = ObserveStarted(mainActions.Quit).Select(_ => Unit.Default);
            QuitKeyReleased = ObserveCanceled(mainActions.Quit).Select(_ => Unit.Default);
        }

        public override void Enable()
        {
            mainActions.Enable();
        }

        public override void Disable()
        {
            mainActions.Disable();
        }
    }
}

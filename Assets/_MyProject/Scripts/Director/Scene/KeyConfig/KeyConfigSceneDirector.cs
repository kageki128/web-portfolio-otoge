using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using MyProject.Actor;
using MyProject.Core;
using R3;

namespace MyProject.Director
{
    public class KeyConfigSceneDirector : ISceneDirector, IDisposable
    {
        static readonly OtogeType[] OtogeTypes = (OtogeType[])Enum.GetValues(typeof(OtogeType));

        public Observable<SceneType> SceneChangeRequest => sceneChangeRequest;
        readonly Subject<SceneType> sceneChangeRequest = new();

        public Observable<Unit> SceneReloadRequest => sceneReloadRequest;
        readonly Subject<Unit> sceneReloadRequest = new();

        readonly PlayerSettingsCore playerSettingsCore;
        readonly RootActorHub rootActorHub;
        readonly KeyConfigActorHub keyConfigActorHub;

        readonly CompositeDisposable disposables = new();

        public KeyConfigSceneDirector(PlayerSettingsCore playerSettingsCore, RootActorHub rootActorHub, KeyConfigActorHub keyConfigActorHub)
        {
            this.playerSettingsCore = playerSettingsCore;
            this.rootActorHub = rootActorHub;
            this.keyConfigActorHub = keyConfigActorHub;
        }

        public async UniTask InitializeAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            keyConfigActorHub.Initialize();
            await UniTask.CompletedTask;
        }

        public async UniTask BeforeEnterAsync(CancellationToken ct)
        {
            // キーの割り当てはアクションが無効でないと変更できない
            rootActorHub.SetOtogeInputEnabled(false);
            // キーはレーン上ではなくこの画面のボタンで表示する
            rootActorHub.SetKeysVisible(false);
            foreach (var otogeType in OtogeTypes)
            {
                keyConfigActorHub.SetKeys(otogeType, rootActorHub.GetKeyNames(otogeType));
            }
            keyConfigActorHub.SetOtogeType(rootActorHub.CurrentOtogeType);
            await UniTask.CompletedTask;
        }

        public async UniTask EnterAsync(CancellationToken ct)
        {
            await keyConfigActorHub.ShowAsync(ct);
        }

        public async UniTask AfterEnterAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            SubscribeActorForCore();
            await UniTask.CompletedTask;
        }

        public void Tick()
        {
        }

        public async UniTask BeforeExitAsync(CancellationToken ct)
        {
            disposables.Clear();
            rootActorHub.SetKeysVisible(true);
            playerSettingsCore.SetKeyBindingOverrides(rootActorHub.SaveKeyBindingOverrides());
            await playerSettingsCore.SaveCurrentSettingsAsync(ct);
        }

        public async UniTask ExitAsync(CancellationToken ct)
        {
            await keyConfigActorHub.HideAsync(ct);
        }

        public void Dispose()
        {
            disposables.Dispose();
            sceneChangeRequest.Dispose();
            sceneReloadRequest.Dispose();
        }

        void SubscribeActorForCore()
        {
            // 切替アニメーションやキー入力待ちの途中で別の操作が割り込まないよう、全ての操作を1本にまとめ、実行中に来た操作は捨てる
            Observable.Merge
                (
                    keyConfigActorHub.OtogeTypeScrolled.Select(direction => ScrollOtogeType(direction)),
                    keyConfigActorHub.KeyPressed.Select(key => RebindKey(key.OtogeType, key.Index)),
                    keyConfigActorHub.Reset.Select(_ => ResetKeys()),
                    keyConfigActorHub.Quit.Select(_ => Quit())
                )
                .SubscribeAwait(async (operation, ct) => await operation(ct), AwaitOperation.Drop)
                .AddTo(disposables);
        }

        Func<CancellationToken, UniTask> ScrollOtogeType(int direction) => async ct =>
        {
            var index = Array.IndexOf(OtogeTypes, rootActorHub.CurrentOtogeType) + direction;
            var otogeType = OtogeTypes[(index + OtogeTypes.Length) % OtogeTypes.Length];
            keyConfigActorHub.SetOtogeType(otogeType);
            await rootActorHub.SwitchOtogeTypeAsync(otogeType, ct);
        };

        Func<CancellationToken, UniTask> RebindKey(OtogeType otogeType, int index) => async ct =>
        {
            keyConfigActorHub.BeginWaiting(otogeType, index);
            await rootActorHub.RebindKeyAsync(otogeType, index, ct);
            keyConfigActorHub.SetKeys(otogeType, rootActorHub.GetKeyNames(otogeType));
            keyConfigActorHub.EndWaiting();
        };

        Func<CancellationToken, UniTask> ResetKeys() => _ =>
        {
            var otogeType = rootActorHub.CurrentOtogeType;
            rootActorHub.ResetKeys(otogeType);
            keyConfigActorHub.SetKeys(otogeType, rootActorHub.GetKeyNames(otogeType));
            return UniTask.CompletedTask;
        };

        Func<CancellationToken, UniTask> Quit() => _ =>
        {
            sceneChangeRequest.OnNext(SceneType.Select);
            return UniTask.CompletedTask;
        };
    }
}

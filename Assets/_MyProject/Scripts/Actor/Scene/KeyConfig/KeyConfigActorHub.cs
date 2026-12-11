using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using MyProject.Core;
using R3;
using TMPro;
using UnityEngine;
using VContainer;

namespace MyProject.Actor
{
    [RequireComponent(typeof(ActorAnimationTimeline))]
    public class KeyConfigActorHub : SceneActorHubBase
    {
        public Observable<int> OtogeTypeScrolled => Observable.Merge(
            keyConfigActionsObserver.OtogeTypeScrolled,
            prevKey.Pressed.Select(_ => -1),
            nextKey.Pressed.Select(_ => 1)
        );
        public Observable<Unit> Reset => Observable.Merge(
            keyConfigActionsObserver.Reset,
            resetKey.Pressed
        );
        public Observable<Unit> Quit => Observable.Merge(
            keyConfigActionsObserver.Quit,
            quitKey.Pressed
        );
        /// <summary>
        /// キー割り当てのボタンが押されたときに、その音ゲーとアクションのインデックスを発行する。
        /// </summary>
        public Observable<(OtogeType OtogeType, int Index)> KeyPressed => Observable.Merge(
            keyButtons.Select(buttons => buttons.KeyPressed.Select(index => (buttons.OtogeType, index)))
        );

        // KeyIconActorの初期化と表示はActorAnimationTimelineに任せる
        [SerializeField] KeyIconActor prevKey;
        [SerializeField] KeyIconActor nextKey;
        [SerializeField] KeyIconActor resetKey;
        [SerializeField] KeyIconActor quitKey;
        [SerializeField] TMP_Text otogeTypeText;
        /// <summary>
        /// 音ゲーごとのキー割り当てのボタン。表示中の音ゲーのものだけを出す。
        /// </summary>
        [SerializeField] List<KeyConfigButtonsActor> keyButtons;

        ActorAnimationTimeline animationTimeline;
        KeyConfigActionsObserver keyConfigActionsObserver;
        readonly CompositeDisposable disposables = new();

        [Inject]
        public void Construct(KeyConfigActionsObserver keyConfigActionsObserver)
        {
            this.keyConfigActionsObserver = keyConfigActionsObserver;
        }

        public override void Initialize()
        {
            animationTimeline = GetComponent<ActorAnimationTimeline>();

            disposables.Clear();
            keyConfigActionsObserver.Disable();
            animationTimeline.Initialize();
            foreach (var buttons in keyButtons)
            {
                buttons.Initialize();
            }

            keyConfigActionsObserver.OtogeTypeScrollStarted
                .Subscribe(direction => (direction > 0 ? nextKey : prevKey).LightUp())
                .AddTo(disposables);
            keyConfigActionsObserver.OtogeTypeScrollCanceled
                .Subscribe(_ =>
                {
                    prevKey.LightDown();
                    nextKey.LightDown();
                })
                .AddTo(disposables);
            keyConfigActionsObserver.ResetKeyPressed
                .Subscribe(_ => resetKey.LightUp())
                .AddTo(disposables);
            keyConfigActionsObserver.ResetKeyReleased
                .Subscribe(_ => resetKey.LightDown())
                .AddTo(disposables);
            keyConfigActionsObserver.QuitKeyPressed
                .Subscribe(_ => quitKey.LightUp())
                .AddTo(disposables);
            keyConfigActionsObserver.QuitKeyReleased
                .Subscribe(_ => quitKey.LightDown())
                .AddTo(disposables);

            gameObject.SetActive(false);
        }

        public override async UniTask ShowAsync(CancellationToken ct)
        {
            gameObject.SetActive(true);
            await animationTimeline.ShowAsync(ct);
            keyConfigActionsObserver.Enable();
        }

        public override async UniTask HideAsync(CancellationToken ct)
        {
            keyConfigActionsObserver.Disable();
            await animationTimeline.HideAsync(ct);
            gameObject.SetActive(false);
        }

        public void SetOtogeType(OtogeType otogeType)
        {
            otogeTypeText.text = otogeType.ToString().ToUpperInvariant();
            FitOtogeTypeTextWidth();
            foreach (var buttons in keyButtons)
            {
                // ボタンの表示切り替えは待つものがない
                var task = buttons.OtogeType == otogeType ? buttons.ShowAsync(CancellationToken.None) : buttons.HideAsync(CancellationToken.None);
                task.Forget();
            }
        }

        public void SetKeys(OtogeType otogeType, IReadOnlyList<string> keyNames) => GetButtons(otogeType).SetKeys(keyNames);

        /// <summary>
        /// キー入力待ちの表示に切り替える。待っている間は押したキーがこの画面の操作にならないよう、キー操作を止める。
        /// 入力待ちの表示はSetKeysで解除される。
        /// </summary>
        public void BeginWaiting(OtogeType otogeType, int index)
        {
            GetButtons(otogeType).SetWaiting(index);
            keyConfigActionsObserver.Disable();
        }

        public void EndWaiting() => keyConfigActionsObserver.Enable();

        /// <summary>
        /// 長いモード名は文字の高さを保ったまま横に縮め、枠の幅に収める。
        /// </summary>
        void FitOtogeTypeTextWidth()
        {
            var rectTransform = otogeTypeText.rectTransform;
            var ratio = rectTransform.rect.width / otogeTypeText.GetPreferredValues(otogeTypeText.text).x;
            rectTransform.localScale = new Vector3(Mathf.Min(1f, ratio), 1f, 1f);
        }

        KeyConfigButtonsActor GetButtons(OtogeType otogeType) => keyButtons.Single(buttons => buttons.OtogeType == otogeType);

        void OnDestroy()
        {
            disposables.Dispose();
        }
    }
}

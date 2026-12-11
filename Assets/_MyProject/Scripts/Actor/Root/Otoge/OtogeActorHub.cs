using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using MyProject.Core;
using R3;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MyProject.Actor
{
    public class OtogeActorHub : RootActorBase
    {
        const float SwitchToNextTypeRemainingBeatThreshold = 1f;

        // 割り当てると操作できなくなるキー。Escはキー変更のキャンセル、QとF1はゲーム中のGameActionsで使う
        static readonly string[] UnbindableKeys =
        {
            "<Keyboard>/escape",
            "<Keyboard>/q",
            "<Keyboard>/f1",
            "<Keyboard>/anyKey",
        };

        public Observable<int> LanePressed;
        public Observable<int> LaneReleased;
        public Observable<Unit> AirPressed;
        public Observable<Unit> AirReleased;
        public OtogeType CurrentOtogeType => currentOtogeType;

        [Header("Otoge Actors")]
        [SerializeField] TetraActor tetraActor;
        [SerializeField] OctaActor octaActor;
        [SerializeField] AirActor airActor;
        [SerializeField] LaundryActor laundryActor;
        [SerializeField] IdolActor idolActor;
        [SerializeField] EffectActor effectActor;
        [SerializeField] MasterActor masterActor;
        [SerializeField] RunActor runActor;
        [SerializeField] ScanActor scanActor;

        [Header("Shared Actors")]
        [SerializeField] OtogeSharedActorBase[] sharedActors;

        readonly HashSet<OtogeType> updatedOtogeTypes = new();
        OtogeType currentOtogeType = OtogeType.Tetra;
        bool hasAppliedOtogeTypeTransition = false;
        OtogeActions otogeActions;
        Dictionary<OtogeType, OtogeActorBase> otogeTypeToActor = new();
        CancellationTokenSource switchOtogeTypeCts;

        public override void Initialize()
        {
            otogeActions = new OtogeActions();
            otogeTypeToActor = new Dictionary<OtogeType, OtogeActorBase>
            {
                { OtogeType.Tetra, tetraActor },
                { OtogeType.Octa, octaActor },
                { OtogeType.Air, airActor },
                { OtogeType.Laundry, laundryActor },
                { OtogeType.Idol, idolActor },
                { OtogeType.Effect, effectActor },
                { OtogeType.Master, masterActor },
                { OtogeType.Run, runActor },
                { OtogeType.Scan, scanActor },
            };
            foreach (var actor in otogeTypeToActor.Values)
            {
                actor.InstallActions(otogeActions);
                actor.Initialize();
            }

            LanePressed = Observable.Merge(otogeTypeToActor.Values.Select(actor => actor.LanePressed));
            LaneReleased = Observable.Merge(otogeTypeToActor.Values.Select(actor => actor.LaneReleased));
            AirPressed = Observable.Merge(otogeTypeToActor.Values.Select(actor => actor.AirPressed));
            AirReleased = Observable.Merge(otogeTypeToActor.Values.Select(actor => actor.AirReleased));
            RefreshKeys();

            DestroyNotes();

            updatedOtogeTypes.Clear();
            updatedOtogeTypes.Add(currentOtogeType);
            hasAppliedOtogeTypeTransition = false;

            gameObject.SetActive(true);
        }

        public override UniTask TransitSceneAsync(SceneType sceneType, CancellationToken ct)
        {
            gameObject.SetActive(true);
            return UniTask.CompletedTask;
        }

        public void SetAcceptsInput(bool acceptsInput)
        {
            foreach (var actor in otogeTypeToActor.Values)
            {
                actor.SetAcceptsInput(acceptsInput);
            }

            if (acceptsInput)
            {
                otogeTypeToActor[currentOtogeType].EnableAcceptedActions();
            }
        }

        public void CreateNotes(IReadOnlyList<NoteCoreBase> noteCores)
        {
            // ノーツを作成
            foreach (var actor in otogeTypeToActor.Values)
            {
                actor.CreateNotes(noteCores);
            }
        }

        public void UpdateNotesByTimeline(int timeline, float currentBeat, float currentScroll, float scrollSpeed)
        {
            foreach (var otogeType in updatedOtogeTypes)
            {
                otogeTypeToActor[otogeType].UpdateNotesByTimeline(timeline, currentBeat, currentScroll, scrollSpeed);
            }
        }

        public void ApplyOtogeTypeTransition(OtogeTypeTransition transition)
        {
            var switchTargetType = GetSwitchTargetType(transition);
            if (hasAppliedOtogeTypeTransition && switchTargetType == currentOtogeType)
            {
                return;
            }

            hasAppliedOtogeTypeTransition = true;
            SwitchOtogeType(switchTargetType);
        }

        /// <summary>
        /// 譜面の進行に関係なく、指定した音ゲーへ切り替える。
        /// </summary>
        public UniTask SwitchOtogeTypeAsync(OtogeType newType, CancellationToken ct)
        {
            return ExecuteSwitchOtogeTypeAsync(newType, ct);
        }

        public void SetKeysVisible(bool visible)
        {
            foreach (var actor in otogeTypeToActor.Values)
            {
                actor.SetKeysVisible(visible);
            }
        }

        public IReadOnlyList<string> GetKeyNames(OtogeType otogeType)
        {
            return GetActionMap(otogeType).actions.Select(KeyName.Of).ToArray();
        }

        /// <summary>
        /// 次に押されたキーをアクションに割り当てる。同じ音ゲー内で既に使われているキーなら、そのアクションと入れ替える。
        /// アクションが有効だと割り当てられないため、音ゲーの入力を無効にした状態で呼ぶ。
        /// </summary>
        public async UniTask RebindKeyAsync(OtogeType otogeType, int index, CancellationToken ct)
        {
            var actionMap = GetActionMap(otogeType);
            var action = actionMap.actions[index];
            var oldPath = action.bindings[0].effectivePath;

            var operation = action.PerformInteractiveRebinding(0)
                .WithControlsHavingToMatchPath("<Keyboard>")
                .WithCancelingThrough("<Keyboard>/escape");
            foreach (var key in UnbindableKeys)
            {
                operation.WithControlsExcluding(key);
            }

            try
            {
                operation.Start();
                await UniTask.WaitUntil(() => operation.completed || operation.canceled, cancellationToken: ct);
                if (operation.completed)
                {
                    var newPath = action.bindings[0].effectivePath;
                    var duplicate = actionMap.actions.FirstOrDefault(other =>
                        other != action && string.Equals(other.bindings[0].effectivePath, newPath, StringComparison.OrdinalIgnoreCase));
                    duplicate?.ApplyBindingOverride(0, oldPath);
                }
            }
            finally
            {
                // 完了済みならCancelは何もしない
                operation.Cancel();
                operation.Dispose();
                otogeTypeToActor[otogeType].SetKeys(actionMap);
            }
        }

        public void ResetKeys(OtogeType otogeType)
        {
            var actionMap = GetActionMap(otogeType);
            actionMap.RemoveAllBindingOverrides();
            otogeTypeToActor[otogeType].SetKeys(actionMap);
        }

        public string SaveKeyBindingOverrides() => otogeActions.asset.SaveBindingOverridesAsJson();

        public void LoadKeyBindingOverrides(string json)
        {
            otogeActions.asset.LoadBindingOverridesFromJson(json);
            RefreshKeys();
        }

        public UniTask HideAndDestroyNotesAsync(CancellationToken ct)
        {
            var tasks = new List<UniTask>();
            foreach (var actor in otogeTypeToActor.Values)
            {
                tasks.Add(actor.HideAndDestroyNotesAsync(ct));
            }

            return UniTask.WhenAll(tasks);
        }

        // アクションマップ名はOtogeTypeの名前と一致させている
        InputActionMap GetActionMap(OtogeType otogeType) => otogeActions.asset.FindActionMap(otogeType.ToString(), true);

        void RefreshKeys()
        {
            foreach (var (otogeType, actor) in otogeTypeToActor)
            {
                actor.SetKeys(GetActionMap(otogeType));
            }
        }

        void DestroyNotes()
        {
            foreach (var actor in otogeTypeToActor.Values)
            {
                actor.DestroyNotes();
            }
        }

        static OtogeType GetSwitchTargetType(OtogeTypeTransition transition)
        {
            return transition.RemainingBeat <= SwitchToNextTypeRemainingBeatThreshold
                ? transition.NextType ?? transition.CurrentType
                : transition.CurrentType;
        }

        void SwitchOtogeType(OtogeType newType)
        {
            switchOtogeTypeCts?.Cancel();
            switchOtogeTypeCts?.Dispose();
            switchOtogeTypeCts = new CancellationTokenSource();
            ExecuteSwitchOtogeTypeAsync(newType, switchOtogeTypeCts.Token).Forget();
        }

        public void ExecuteEvent()
        {
            otogeTypeToActor[currentOtogeType].ExecuteEvent().Forget();
        }

        public void SetSharedActorsState(OtogeType otogeType)
        {
            foreach (var sharedActor in sharedActors)
            {
                if (sharedActor == null) continue;
                sharedActor.SetState(otogeType);
            }
        }

        async UniTask ExecuteSwitchOtogeTypeAsync(OtogeType newType, CancellationToken ct)
        {
            var oldType = currentOtogeType;

            if (newType == oldType)
            {
                await UniTask.WhenAll
                (
                    otogeTypeToActor[newType].ShowAsync(ct),
                    SetSharedActorsStateAsync(newType, ct)
                );
                return;
            }

            currentOtogeType = newType;

            updatedOtogeTypes.Add(newType);

            await UniTask.WhenAll
            (
                otogeTypeToActor[oldType].HideAsync(ct),
                otogeTypeToActor[newType].ShowAsync(ct),
                SetSharedActorsStateAsync(newType, ct)
            );

            updatedOtogeTypes.Remove(oldType);
        }

        async UniTask SetSharedActorsStateAsync(OtogeType otogeType, CancellationToken ct)
        {
            var tasks = new List<UniTask>();
            foreach (var sharedActor in sharedActors)
            {
                if (sharedActor == null) continue;
                tasks.Add(sharedActor.SetStateAsync(otogeType, ct));
            }

            await UniTask.WhenAll(tasks);
        }

        void OnDestroy()
        {
            switchOtogeTypeCts?.Cancel();
            switchOtogeTypeCts?.Dispose();
            switchOtogeTypeCts = null;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using MyProject.Core;
using R3;
using UnityEngine;

namespace MyProject.Actor
{
    public abstract class OtogeActorBase : ActorBase
    {
        public Observable<int> LanePressed;
        public Observable<int> LaneReleased;
        public Observable<Unit> AirPressed;
        public Observable<Unit> AirReleased;

        /// <summary>
        /// レーンごとのタップ範囲。リストのインデックスがレーン番号に対応する。
        /// </summary>
        [SerializeField] List<PointerEventObserver> laneTouchAreas = new();

        /// <summary>
        /// レーン外のタップ範囲。レーン外で押してからレーンへ滑り込んだ指を追跡するため、レーンより奥に画面全体を覆うように置く。
        /// </summary>
        [SerializeField] PointerEventObserver outsideTouchArea;

        protected readonly List<NoteActorBase> NoteActors = new();
        protected abstract OtogeType ActorOtogeType { get; }
        protected virtual float ScrollSpeedMultiplier => 1f;
        protected ActionsObserverBase ActionsObserver { get; set; }

        readonly Subject<int> lanePressed = new();
        readonly Subject<int> laneReleased = new();
        readonly Dictionary<int, int> lanePressCounts = new();
        // 押下中のポインターと、そのポインターが今乗っているレーン(どのレーンにも乗っていなければnull)
        readonly Dictionary<int, int?> pointerIdToLane = new();
        bool acceptsInput;
        bool actionsEnabled;

        public abstract void InstallActions(OtogeActions otogeActions);

        public abstract void CreateNotes(IReadOnlyList<NoteCoreBase> noteCores);

        public void SetAcceptsInput(bool acceptsInput)
        {
            this.acceptsInput = acceptsInput;
            if (!acceptsInput)
            {
                DisableActions();
            }
        }

        public void EnableAcceptedActions()
        {
            EnableActionsIfAccepted();
        }

        protected bool IsOwnedNote(NoteCoreBase noteCore)
        {
            return noteCore.Property.OtogeType == ActorOtogeType;
        }

        public virtual void UpdateNotesByTimeline(int timeline, float currentBeat, float currentScroll, float scrollSpeed)
        {
            var adjustedScrollSpeed = scrollSpeed * ScrollSpeedMultiplier;
            foreach (var noteActor in NoteActors)
            {
                if (noteActor.NoteCore.Property.Timeline == timeline)
                {
                    noteActor.SetPosition(currentBeat, currentScroll, adjustedScrollSpeed);
                }
            }
        }

        public virtual UniTask ExecuteEvent()
        {
            return UniTask.CompletedTask;
        }

        public void DestroyNotes()
        {
            foreach (var noteActor in NoteActors)
            {
                noteActor.Destroy();
            }
            NoteActors.Clear();
        }

        public async UniTask HideAndDestroyNotesAsync(CancellationToken ct)
        {
            var tasks = new List<UniTask>();
            foreach (var noteActor in NoteActors)
            {
                tasks.Add(noteActor.HideAsync(ct));
            }

            await UniTask.WhenAll(tasks);
            DestroyNotes();
        }

        protected static async UniTask SwitchActionsAfterDelayAsync(Action switchActions, CancellationToken ct)
        {
            await UniTask.Delay(TimeSpan.FromSeconds(OtogeAppearance.SwitchActionsDelay), cancellationToken: ct);
            switchActions();
        }

        protected void EnableActionsIfAccepted()
        {
            if (acceptsInput)
            {
                ActionsObserver.Enable();
                actionsEnabled = true;
            }
        }

        protected void DisableActions()
        {
            ActionsObserver.Disable();
            actionsEnabled = false;

            // 押下中のタッチはPointerUpが届かなくなるため、ここで離したことにする
            foreach (var lane in pointerIdToLane.Values)
            {
                if (lane is { } l)
                {
                    ReleaseLane(l);
                }
            }
            pointerIdToLane.Clear();
        }

        /// <summary>
        /// キー入力とタップ入力を統合してLanePressed/LaneReleasedを構築する。
        /// タップは指が今乗っているレーンを押下しているものとして扱い、指がレーン間を移動すると押下レーンも追従する。
        /// 同じレーンが複数のキーや指で押されている間は、全て離されるまでLaneReleasedを発行しない。
        /// </summary>
        protected void InstallLaneInput(Observable<int> keyPressed, Observable<int> keyReleased)
        {
            lanePressed.AddTo(this);
            laneReleased.AddTo(this);
            keyPressed.Subscribe(PressLane).AddTo(this);
            keyReleased.Subscribe(ReleaseLane).AddTo(this);

            for (var i = 0; i < laneTouchAreas.Count; i++)
            {
                var lane = i;
                var area = laneTouchAreas[lane];
                area.PointerDown
                    .Where(_ => actionsEnabled)
                    .Subscribe(e => MovePointer(e.pointerId, lane))
                    .AddTo(this);
                area.PointerEntered
                    .Where(e => pointerIdToLane.ContainsKey(e.pointerId))
                    .Subscribe(e => MovePointer(e.pointerId, lane))
                    .AddTo(this);
                area.PointerExited
                    .Where(e => pointerIdToLane.GetValueOrDefault(e.pointerId) == lane)
                    .Subscribe(e => MovePointer(e.pointerId, null))
                    .AddTo(this);
                area.PointerUp
                    .Subscribe(e => ReleasePointer(e.pointerId))
                    .AddTo(this);
            }

            // レーン外で押した指は、どのレーンにも乗っていない状態で追跡を開始する
            outsideTouchArea.PointerDown
                .Where(_ => actionsEnabled)
                .Subscribe(e => pointerIdToLane[e.pointerId] = null)
                .AddTo(this);
            outsideTouchArea.PointerUp
                .Subscribe(e => ReleasePointer(e.pointerId))
                .AddTo(this);

            LanePressed = lanePressed;
            LaneReleased = laneReleased;
        }

        /// <summary>
        /// ポインターの追跡を終了する。PointerUpは指が移動していても押下を開始したエリアに届く。
        /// </summary>
        void ReleasePointer(int pointerId)
        {
            MovePointer(pointerId, null);
            pointerIdToLane.Remove(pointerId);
        }

        /// <summary>
        /// ポインターが乗っているレーンを更新し、差分を押下・離上として反映する。
        /// </summary>
        void MovePointer(int pointerId, int? lane)
        {
            var current = pointerIdToLane.GetValueOrDefault(pointerId);
            if (current == lane)
            {
                return;
            }

            if (current is { } released)
            {
                ReleaseLane(released);
            }
            if (lane is { } pressed)
            {
                PressLane(pressed);
            }
            pointerIdToLane[pointerId] = lane;
        }

        void PressLane(int lane)
        {
            var count = lanePressCounts.GetValueOrDefault(lane) + 1;
            lanePressCounts[lane] = count;
            if (count == 1)
            {
                lanePressed.OnNext(lane);
            }
        }

        void ReleaseLane(int lane)
        {
            var count = lanePressCounts[lane] - 1;
            lanePressCounts[lane] = count;
            if (count == 0)
            {
                laneReleased.OnNext(lane);
            }
        }
    }
}

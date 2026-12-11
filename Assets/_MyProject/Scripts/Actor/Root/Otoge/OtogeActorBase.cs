using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using MyProject.Core;
using R3;
using UnityEngine;
using UnityEngine.EventSystems;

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

        // フリックとみなす移動距離(画面の高さに対する割合)
        const float FlickThresholdScreenRatio = 0.05f;

        readonly Subject<int> lanePressed = new();
        readonly Subject<int> laneReleased = new();
        readonly Subject<Unit> airFlicked = new();
        readonly Subject<Unit> airFlickEnded = new();
        readonly Dictionary<int, int> lanePressCounts = new();
        // 押下中のポインターと、そのポインターが今乗っているレーン(どのレーンにも乗っていなければnull)
        readonly Dictionary<int, int?> pointerIdToLane = new();
        // 直前のフリック位置。まだフリックしていないポインターは押下位置を起点とする
        readonly Dictionary<int, Vector2> pointerIdToFlickOrigin = new();
        bool acceptsInput;
        bool actionsEnabled;
        // falseなら同じレーンを押している数に関わらず、押下・離上のたびにそのまま発行する
        bool countsLanePresses = true;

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
            pointerIdToFlickOrigin.Clear();
        }

        /// <summary>
        /// キー入力とタップ入力を統合してLanePressed/LaneReleasedを構築する。
        /// タップは指が今乗っているレーンを押下しているものとして扱い、指がレーン間を移動すると押下レーンも追従する。
        /// 同じレーンが複数のキーや指で押されている間は、全て離されるまでLaneReleasedを発行しない。
        /// </summary>
        protected void InstallLaneInput(Observable<int> keyPressed, Observable<int> keyReleased)
        {
            InstallPressInput(keyPressed, keyReleased);

            for (var i = 0; i < laneTouchAreas.Count; i++)
            {
                var lane = i;
                var area = laneTouchAreas[lane];
                area.PointerEntered
                    .Where(e => pointerIdToLane.ContainsKey(e.pointerId))
                    .Subscribe(e => MovePointer(e.pointerId, lane))
                    .AddTo(this);
                area.PointerExited
                    .Where(e => pointerIdToLane.GetValueOrDefault(e.pointerId) == lane)
                    .Subscribe(e => MovePointer(e.pointerId, null))
                    .AddTo(this);
            }

            // レーン外で押した指は、どのレーンにも乗っていない状態で追跡を開始する
            outsideTouchArea.PointerDown
                .Where(_ => actionsEnabled)
                .Subscribe(e => BeginPointer(e.pointerId, null))
                .AddTo(this);
            outsideTouchArea.PointerUp
                .Subscribe(e => ReleasePointer(e.pointerId))
                .AddTo(this);
        }

        /// <summary>
        /// 太鼓のように押した瞬間だけを入力とするLanePressed/LaneReleasedを構築する。
        /// 指の移動は追わず、連打のために同じレーンが押下中でも押すたびにLanePressedを発行する。
        /// </summary>
        protected void InstallTapInput(Observable<int> keyPressed, Observable<int> keyReleased)
        {
            countsLanePresses = false;
            InstallPressInput(keyPressed, keyReleased);
        }

        void InstallPressInput(Observable<int> keyPressed, Observable<int> keyReleased)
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
                    .Subscribe(e => BeginPointer(e.pointerId, lane))
                    .AddTo(this);
                area.PointerUp
                    .Subscribe(e => ReleasePointer(e.pointerId))
                    .AddTo(this);
            }

            LanePressed = lanePressed;
            LaneReleased = laneReleased;
        }

        /// <summary>
        /// キーのAir入力とフリックを統合してAirPressed/AirReleasedを構築する。
        /// フリックは方向を問わず、押下と同時に離上を発行する。InstallLaneInputで追跡中のポインターのみ対象。
        /// </summary>
        protected void InstallAirInput(Observable<Unit> keyPressed, Observable<Unit> keyReleased)
        {
            airFlicked.AddTo(this);
            airFlickEnded.AddTo(this);

            // Dragは指が移動していても押下を開始したエリアに届く
            foreach (var area in laneTouchAreas.Append(outsideTouchArea))
            {
                area.Dragged
                    .Where(e => pointerIdToLane.ContainsKey(e.pointerId))
                    .Subscribe(DetectFlick)
                    .AddTo(this);
            }

            AirPressed = Observable.Merge(keyPressed, airFlicked);
            AirReleased = Observable.Merge(keyReleased, airFlickEnded);
        }

        void DetectFlick(PointerEventData eventData)
        {
            var origin = pointerIdToFlickOrigin.GetValueOrDefault(eventData.pointerId, eventData.pressPosition);
            if (Vector2.Distance(origin, eventData.position) < Screen.height * FlickThresholdScreenRatio)
            {
                return;
            }

            pointerIdToFlickOrigin[eventData.pointerId] = eventData.position;
            airFlicked.OnNext(Unit.Default);
            airFlickEnded.OnNext(Unit.Default);
        }

        /// <summary>
        /// ポインターの追跡を開始し、乗っているレーンを押下する。
        /// </summary>
        void BeginPointer(int pointerId, int? lane)
        {
            pointerIdToLane[pointerId] = lane;
            if (lane is { } pressed)
            {
                PressLane(pressed);
            }
        }

        /// <summary>
        /// ポインターの追跡を終了し、乗っていたレーンを離す。PointerUpは指が移動していても押下を開始したエリアに届く。
        /// </summary>
        void ReleasePointer(int pointerId)
        {
            pointerIdToFlickOrigin.Remove(pointerId);
            if (pointerIdToLane.Remove(pointerId, out var lane) && lane is { } released)
            {
                ReleaseLane(released);
            }
        }

        /// <summary>
        /// ポインターが乗っているレーンを更新し、差分を押下・離上として反映する。
        /// </summary>
        void MovePointer(int pointerId, int? lane)
        {
            var current = pointerIdToLane[pointerId];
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
            if (count == 1 || !countsLanePresses)
            {
                lanePressed.OnNext(lane);
            }
        }

        void ReleaseLane(int lane)
        {
            var count = lanePressCounts[lane] - 1;
            lanePressCounts[lane] = count;
            if (count == 0 || !countsLanePresses)
            {
                laneReleased.OnNext(lane);
            }
        }
    }
}

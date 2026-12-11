using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using MyProject.Core;
using LitMotion;
using R3;
using UnityEngine;

namespace MyProject.Actor
{
    public class MasterActor : OtogeActorBase
    {
        const float ScrollSpeedMultiplierValue = 1.4f;
        const int DonLane = 0;
        const float DrumPressedOffsetY = -0.1f;
        const float DrumReleaseDuration = 0.1f;

        protected override OtogeType ActorOtogeType => OtogeType.Master;
        protected override float ScrollSpeedMultiplier => ScrollSpeedMultiplierValue;

        [SerializeField] GameObject noteParent;
        [SerializeField] MasterTapActor tapPrefab;
        [SerializeField] MasterMeasureLineActor measureLinePrefab;
        [SerializeField] LaneLightActor laneLightActor;
        [SerializeField] LaneKeysActor laneKeysActor;
        [SerializeField] JudgeEffectFactory judgeEffectFactory;
        // ドンのタップ範囲の見た目。押されている間は少し沈む
        [SerializeField] SpriteRenderer drum;

        Vector3 drumBasePosition;
        Color drumBaseColor;
        MotionHandle drumReleaseHandle;
        MotionHandle drumFadeHandle;

        public override void InstallActions(OtogeActions otogeActions)
        {
            var masterActionsObserver = new MasterActionsObserver(otogeActions);
            ActionsObserver = masterActionsObserver;
            InstallLaneInput(masterActionsObserver.LanePressed, masterActionsObserver.LaneReleased);
            AirPressed = Observable.Empty<Unit>();
            AirReleased = Observable.Empty<Unit>();
        }

        public override void Initialize()
        {
            DestroyNotes();
            laneLightActor.Initialize();
            laneKeysActor.Initialize();
            judgeEffectFactory.Initialize();

            LanePressed.Subscribe(lane => laneLightActor.LightUp(lane)).AddTo(this);
            LanePressed.Subscribe(lane => laneKeysActor.LightUpLane(lane)).AddTo(this);
            LaneAllReleased.Subscribe(lane => laneLightActor.LightDown(lane)).AddTo(this);
            LaneAllReleased.Subscribe(lane => laneKeysActor.LightDownLane(lane)).AddTo(this);

            drumBasePosition = drum.transform.localPosition;
            drumBaseColor = drum.color;
            drum.color = WithAlpha(drumBaseColor, 0f);
            LanePressed.Where(lane => lane == DonLane).Subscribe(_ => PressDrum()).AddTo(this);
            LaneAllReleased.Where(lane => lane == DonLane).Subscribe(_ => ReleaseDrum()).AddTo(this);

            gameObject.SetActive(false);
            DisableActions();
        }

        public override async UniTask ShowAsync(CancellationToken ct)
        {
            gameObject.SetActive(true);

            var showTasks = new List<UniTask>
            {
                SwitchActionsAfterDelayAsync(EnableActionsIfAccepted, ct),
                laneLightActor.ShowAsync(ct),
                laneKeysActor.ShowAsync(ct),
                FadeDrumAsync(drumBaseColor.a, ct)
            };
            foreach (var noteActor in NoteActors)
            {
                showTasks.Add(noteActor.ShowAsync(ct));
            }
            await UniTask.WhenAll(showTasks);
        }

        public override async UniTask HideAsync(CancellationToken ct)
        {
            var hideTasks = new List<UniTask>
            {
                SwitchActionsAfterDelayAsync(DisableActions, ct),
                laneLightActor.HideAsync(ct),
                laneKeysActor.HideAsync(ct),
                FadeDrumAsync(0f, ct)
            };
            foreach (var noteActor in NoteActors)
            {
                hideTasks.Add(noteActor.HideAsync(ct));
            }
            await UniTask.WhenAll(hideTasks);

            gameObject.SetActive(false);
        }

        public override void CreateNotes(IReadOnlyList<NoteCoreBase> noteCores)
        {
            DestroyNotes();
            foreach (var noteCore in noteCores)
            {
                if (!IsOwnedNote(noteCore))
                {
                    continue;
                }

                NoteActorBase noteActor = noteCore.Property.NoteType switch
                {
                    NoteType.Tap => Instantiate(tapPrefab, noteParent.transform),
                    NoteType.MeasureLine => Instantiate(measureLinePrefab, noteParent.transform),
                    _ => null
                };

                if (noteActor == null)
                {
                    continue;
                }
                noteActor.Initialize();
                noteActor.Install(noteCore, judgeEffectFactory);
                NoteActors.Add(noteActor);
            }
        }

        void PressDrum()
        {
            drumReleaseHandle.TryCancel();
            drum.transform.localPosition = drumBasePosition + Vector3.up * DrumPressedOffsetY;
        }

        void ReleaseDrum()
        {
            drumReleaseHandle = LMotion.Create(drum.transform.localPosition, drumBasePosition, DrumReleaseDuration)
                .Bind(position => drum.transform.localPosition = position)
                .AddTo(this);
        }

        UniTask FadeDrumAsync(float alpha, CancellationToken ct)
        {
            drumFadeHandle.TryCancel();
            drumFadeHandle = LMotion.Create(drum.color, WithAlpha(drumBaseColor, alpha), OtogeAppearance.StateTransitionDuration)
                .WithEase(OtogeAppearance.StateTransitionEase)
                .Bind(color => drum.color = color)
                .AddTo(this);
            return drumFadeHandle.ToUniTask(CancelBehavior.Cancel, false, ct);
        }

        static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }
    }
}

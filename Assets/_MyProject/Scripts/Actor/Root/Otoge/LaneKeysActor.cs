using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using LitMotion;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MyProject.Actor
{
    public class LaneKeysActor : ActorBase
    {
        const int AirLane = -1;
        const float FadeDuration = 0.033f;
        const float ActiveAlpha = 1f;

        /// <summary>
        /// アクションマップのアクションと同じ順番で並べる。
        /// </summary>
        [SerializeField] List<KeyLabelActor> keyLabels;
        [SerializeField] SpriteRenderer airKeyRenderer;

        int[] labelLanes;
        MotionHandle airRendererHandle;
        Color baseAirRendererColor;

        public override void Initialize()
        {
            foreach (var keyLabel in keyLabels)
            {
                keyLabel.Initialize();
            }

            if (airKeyRenderer != null)
            {
                baseAirRendererColor = airKeyRenderer.color;
            }

            gameObject.SetActive(false);
        }

        public override UniTask HideAsync(CancellationToken ct)
        {
            gameObject.SetActive(false);
            return UniTask.CompletedTask;
        }

        public override UniTask ShowAsync(CancellationToken ct)
        {
            foreach (var keyLabel in keyLabels)
            {
                keyLabel.ShowAsync(ct).Forget();
            }

            if (airKeyRenderer != null)
            {
                airRendererHandle.TryCancel();
                airKeyRenderer.color = baseAirRendererColor;
            }

            gameObject.SetActive(true);
            return UniTask.CompletedTask;
        }

        /// <summary>
        /// アクションマップの現在の割り当てをラベルに表示する。
        /// </summary>
        public void SetKeys(InputActionMap actionMap)
        {
            var actions = actionMap.actions;
            if (actions.Count != keyLabels.Count)
            {
                throw new InvalidOperationException($"Key label count ({keyLabels.Count}) does not match action count ({actions.Count}) of '{actionMap.name}'.");
            }

            labelLanes = actions.Select(ToLane).ToArray();
            for (var i = 0; i < keyLabels.Count; i++)
            {
                keyLabels[i].SetKey(KeyName.Of(actions[i]));
            }
        }

        /// <summary>
        /// キーの表示を出し入れする。音ゲーの表示切り替えとは独立して保たれる。
        /// </summary>
        public void SetVisible(bool visible)
        {
            foreach (var keyLabel in keyLabels)
            {
                keyLabel.gameObject.SetActive(visible);
            }

            if (airKeyRenderer != null)
            {
                airKeyRenderer.gameObject.SetActive(visible);
            }
        }

        public void LightUpLane(int lane)
        {
            foreach (var keyLabel in GetLabelsOnLane(lane))
            {
                keyLabel.LightUp();
            }
        }

        public void LightDownLane(int lane)
        {
            foreach (var keyLabel in GetLabelsOnLane(lane))
            {
                keyLabel.LightDown();
            }
        }

        public void LightUpAir()
        {
            LightUpLane(AirLane);
            airRendererHandle.TryCancel();
            var color = baseAirRendererColor;
            color.a = ActiveAlpha;
            airKeyRenderer.color = color;
        }

        public void LightDownAir()
        {
            LightDownLane(AirLane);
            airRendererHandle.TryCancel();
            airRendererHandle = LMotion.Create(airKeyRenderer.color, baseAirRendererColor, FadeDuration)
                .Bind(value => airKeyRenderer.color = value)
                .AddTo(this);
        }

        IEnumerable<KeyLabelActor> GetLabelsOnLane(int lane)
        {
            return keyLabels.Where((_, i) => labelLanes[i] == lane);
        }

        /// <summary>
        /// アクション名("Lane{n}" / "Lane{n}_L" / "Lane{n}_R" / "Air")からレーン番号を求める。
        /// </summary>
        static int ToLane(InputAction action)
        {
            return action.name == "Air" ? AirLane : action.name["Lane".Length] - '0';
        }
    }
}

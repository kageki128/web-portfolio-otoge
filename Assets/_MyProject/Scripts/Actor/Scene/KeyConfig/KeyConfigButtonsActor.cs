using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using MyProject.Core;
using R3;
using UnityEngine;

namespace MyProject.Actor
{
    /// <summary>
    /// 1つの音ゲーのキー割り当てを変更するボタン群。
    /// </summary>
    public class KeyConfigButtonsActor : ActorBase
    {
        const string WaitingText = "?";

        [field: SerializeField] public OtogeType OtogeType { get; private set; }

        /// <summary>
        /// ボタンが押されたときに、そのボタンのインデックス(アクションマップ内のアクションの順番)を発行する。
        /// </summary>
        public Observable<int> KeyPressed { get; private set; }

        /// <summary>
        /// アクションマップのアクションと同じ順番で並べる。
        /// </summary>
        [SerializeField] List<KeyIconActor> keys;

        public override void Initialize()
        {
            foreach (var key in keys)
            {
                key.Initialize();
            }
            KeyPressed = Observable.Merge(keys.Select((key, i) => key.Pressed.Select(_ => i)));
            gameObject.SetActive(false);
        }

        public override UniTask ShowAsync(CancellationToken ct)
        {
            gameObject.SetActive(true);
            return UniTask.WhenAll(keys.Select(key => key.ShowAsync(ct)));
        }

        public override async UniTask HideAsync(CancellationToken ct)
        {
            await UniTask.WhenAll(keys.Select(key => key.HideAsync(ct)));
            gameObject.SetActive(false);
        }

        public void SetKeys(IReadOnlyList<string> keyNames)
        {
            if (keyNames.Count != keys.Count)
            {
                throw new InvalidOperationException($"Key button count ({keys.Count}) does not match key count ({keyNames.Count}) of {OtogeType}.");
            }

            for (var i = 0; i < keys.Count; i++)
            {
                SetText(keys[i], keyNames[i]);
                keys[i].SetBlinking(false);
            }
        }

        /// <summary>
        /// キー入力待ちの表示にする。次にSetKeysを呼ぶまで点滅させる。
        /// </summary>
        public void SetWaiting(int index)
        {
            SetText(keys[index], WaitingText);
            keys[index].SetBlinking(true);
        }

        static void SetText(KeyIconActor key, string value)
        {
            key.SetText(value);
            key.FitWidthToText();
        }
    }
}

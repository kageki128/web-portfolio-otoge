using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using MyProject.Core;
using NUnit.Framework;

namespace MyProject.Tests.EditMode
{
    public class PlayerSettingsCoreTests
    {
        [Test]
        public void SelectedBeatmapType_初期値はNormal()
        {
            var playerSettingsCore = CreatePlayerSettingsCore();

            Assert.That(playerSettingsCore.SelectedBeatmapType.CurrentValue, Is.EqualTo(BeatmapType.Normal));
        }

        [Test]
        public void IsAutoPlay_初期値はFalse()
        {
            var playerSettingsCore = CreatePlayerSettingsCore();

            Assert.That(playerSettingsCore.IsAutoPlay.CurrentValue, Is.False);
        }

        [Test]
        public void ChangeAutoPlay_呼ぶたびに有効無効が切り替わる()
        {
            var playerSettingsCore = CreatePlayerSettingsCore();

            playerSettingsCore.ChangeAutoPlay();
            Assert.That(playerSettingsCore.IsAutoPlay.CurrentValue, Is.True);

            playerSettingsCore.ChangeAutoPlay();
            Assert.That(playerSettingsCore.IsAutoPlay.CurrentValue, Is.False);
        }

        [Test]
        public void ChangeBeatmapType_正方向でHard_負方向でNormalへ変わる()
        {
            var playerSettingsCore = CreatePlayerSettingsCore();

            playerSettingsCore.ChangeBeatmapType(1);
            Assert.That(playerSettingsCore.SelectedBeatmapType.CurrentValue, Is.EqualTo(BeatmapType.Hard));

            playerSettingsCore.ChangeBeatmapType(-1);
            Assert.That(playerSettingsCore.SelectedBeatmapType.CurrentValue, Is.EqualTo(BeatmapType.Normal));
        }

        [Test]
        public void ChangeBeatmapType_上下端で止まる()
        {
            var playerSettingsCore = CreatePlayerSettingsCore();

            playerSettingsCore.ChangeBeatmapType(-1);
            Assert.That(playerSettingsCore.SelectedBeatmapType.CurrentValue, Is.EqualTo(BeatmapType.Normal));

            playerSettingsCore.ChangeBeatmapType(1);
            playerSettingsCore.ChangeBeatmapType(1);
            Assert.That(playerSettingsCore.SelectedBeatmapType.CurrentValue, Is.EqualTo(BeatmapType.Hard));
        }

        [Test]
        public void CanChangeBeatmapType_端の方向へは変更できない()
        {
            var playerSettingsCore = CreatePlayerSettingsCore();

            Assert.That(playerSettingsCore.CanChangeBeatmapType(-1), Is.False);
            Assert.That(playerSettingsCore.CanChangeBeatmapType(1), Is.True);

            playerSettingsCore.ChangeBeatmapType(1);
            Assert.That(playerSettingsCore.CanChangeBeatmapType(-1), Is.True);
            Assert.That(playerSettingsCore.CanChangeBeatmapType(1), Is.False);
        }

        [Test]
        public void SetBeatmapType_Demoは選べない()
        {
            var playerSettingsCore = CreatePlayerSettingsCore();

            Assert.Throws<ArgumentOutOfRangeException>(() => playerSettingsCore.SetBeatmapType(BeatmapType.Demo));
        }

        [Test]
        public void LoadSavedSettingsAsync_セーブデータが無い場合はデフォルト値のまま()
        {
            var playerSettingsCore = CreatePlayerSettingsCore();

            playerSettingsCore.LoadSavedSettingsAsync(CancellationToken.None).GetAwaiter().GetResult();

            Assert.That(playerSettingsCore.ScrollSpeed.CurrentValue, Is.EqualTo(6f).Within(0.0001f));
            Assert.That(playerSettingsCore.NoteOffset.CurrentValue, Is.EqualTo(-0.045f).Within(0.0001f));
        }

        [Test]
        public void LoadSavedSettingsAsync_セーブデータがある場合は値を反映する()
        {
            var repository = new FakeSaveDataRepository
            {
                LoadResult = new PlayerSettingsSaveDataCore(12.34f, 0.1234f, "overrides"),
            };
            var playerSettingsCore = CreatePlayerSettingsCore(repository);

            playerSettingsCore.LoadSavedSettingsAsync(CancellationToken.None).GetAwaiter().GetResult();

            Assert.That(playerSettingsCore.ScrollSpeed.CurrentValue, Is.EqualTo(12.3f).Within(0.0001f));
            Assert.That(playerSettingsCore.NoteOffset.CurrentValue, Is.EqualTo(0.123f).Within(0.0001f));
            Assert.That(playerSettingsCore.KeyBindingOverrides, Is.EqualTo("overrides"));
        }

        [Test]
        public void SaveCurrentSettingsAsync_現在の設定を保存する()
        {
            var repository = new FakeSaveDataRepository();
            var playerSettingsCore = CreatePlayerSettingsCore(repository);
            playerSettingsCore.SetScrollSpeed(7.89f);
            playerSettingsCore.SetNoteOffset(0.01234f);
            playerSettingsCore.SetKeyBindingOverrides("overrides");

            playerSettingsCore.SaveCurrentSettingsAsync(CancellationToken.None).GetAwaiter().GetResult();

            Assert.That(repository.SavedData.ScrollSpeed, Is.EqualTo(7.9f).Within(0.0001f));
            Assert.That(repository.SavedData.NoteOffset, Is.EqualTo(0.012f).Within(0.0001f));
            Assert.That(repository.SavedData.KeyBindingOverrides, Is.EqualTo("overrides"));
        }

        PlayerSettingsCore CreatePlayerSettingsCore(FakeSaveDataRepository repository = null)
        {
            return new PlayerSettingsCore(repository ?? new FakeSaveDataRepository());
        }

        class FakeSaveDataRepository : ISaveDataRepository
        {
            public PlayerSettingsSaveDataCore LoadResult { get; set; }
            public PlayerSettingsSaveDataCore SavedData { get; private set; }

            public UniTask SavePlayerSettingsAsync(PlayerSettingsSaveDataCore saveData, CancellationToken ct)
            {
                SavedData = saveData;
                return UniTask.CompletedTask;
            }

            public UniTask<PlayerSettingsSaveDataCore> LoadPlayerSettingsAsync(CancellationToken ct)
            {
                return UniTask.FromResult(LoadResult);
            }

            public UniTask SaveScoreAsync(ScoreSaveDataCore saveData, CancellationToken ct)
            {
                return UniTask.CompletedTask;
            }

            public UniTask<ScoreSaveDataCore> LoadScoreAsync(CancellationToken ct)
            {
                return UniTask.FromResult<ScoreSaveDataCore>(null);
            }
        }
    }
}

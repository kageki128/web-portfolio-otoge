namespace MyProject.Core
{
    public class PlayerSettingsSaveDataCore
    {
        public float ScrollSpeed { get; }
        public float NoteOffset { get; }
        /// <summary>
        /// キー割り当ての変更内容。中身はActor層が解釈する。キーコンフィグ導入前のセーブデータではnull。
        /// </summary>
        public string KeyBindingOverrides { get; }

        public PlayerSettingsSaveDataCore(float scrollSpeed, float noteOffset, string keyBindingOverrides)
        {
            ScrollSpeed = scrollSpeed;
            NoteOffset = noteOffset;
            KeyBindingOverrides = keyBindingOverrides;
        }
    }
}

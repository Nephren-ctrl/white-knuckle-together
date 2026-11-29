using JetBrains.Annotations;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WhiteKnuckleTogether {
    internal sealed class WKTDisabledNotice : MonoBehaviour {
        private const string c_text = "White Knuckle Together is off: it doesn't support this version of the game yet.";
        private static readonly GUIContent s_content = new(c_text);
        private GUIStyle? m_style;
        private Texture2D? m_background;

        [UsedImplicitly]
        private void OnGUI() {
            if (SceneManager.GetActiveScene().name != WKTSceneConsts.MAIN_MENU) return;
            var padding = Mathf.RoundToInt(Screen.height / 108f);
            if (m_style == null) {
                m_background = new Texture2D(1, 1);
                m_background.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.55f));
                m_background.Apply();
                m_style = new GUIStyle(GUI.skin.label) {
                    fontSize = Mathf.RoundToInt(Screen.height / 54f), normal = { background = m_background, textColor = Color.white },
                    padding = new RectOffset(padding, padding, padding, padding)
                };
            }
            var size = m_style.CalcSize(s_content);
            var margin = Screen.height / 60f;
            GUI.Label(new Rect(Screen.width - margin - size.x, Screen.height - margin - size.y, size.x, size.y), s_content, m_style);
        }

        [UsedImplicitly]
        private void OnDestroy() {
            if (m_background != null)
                Destroy(m_background);
        }
    }
}

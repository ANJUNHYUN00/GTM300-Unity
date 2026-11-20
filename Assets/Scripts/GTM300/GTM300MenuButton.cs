// -----------------------------------------------------------------------------
//  GTM300MenuButton.cs
//  상단 메뉴의 버튼 하나. 시선으로 응시하면 레이아웃이 전환됩니다.
// -----------------------------------------------------------------------------
using UnityEngine;

namespace Panacea.GTM300
{
    [RequireComponent(typeof(Renderer))]
    public class GTM300MenuButton : MonoBehaviour, IGTM300Gazeable
    {
        [Tooltip("이 버튼이 선택하는 레이아웃 번호 (0=왼쪽 1=오른쪽 2=상단 3=하단)")]
        public int index;

        [Tooltip("소속 메뉴. 씬 생성 시 자동 연결됩니다.")]
        public GTM300LayoutMenu menu;

        public Color idleColor     = new Color(0.10f, 0.35f, 0.45f);
        public Color hoverColor    = new Color(0.25f, 0.85f, 1.00f);
        public Color selectedColor = new Color(1.00f, 0.55f, 0.10f);

        private Renderer rend;
        private MaterialPropertyBlock mpb;
        private bool isSelected;
        private bool isHovered;
        private float progress;

        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private void Awake()
        {
            rend = GetComponent<Renderer>();
            mpb  = new MaterialPropertyBlock();
            Refresh();
        }

        public void SetSelected(bool selected)
        {
            isSelected = selected;
            Refresh();
        }

        public void OnGazeEnter()
        {
            isHovered = true;
            progress = 0f;
            Refresh();
        }

        public void OnGazeStay(float progress01)
        {
            progress = progress01;
            Refresh();
        }

        public void OnGazeExit()
        {
            isHovered = false;
            progress = 0f;
            Refresh();
        }

        public void OnGazeSelect()
        {
            if (menu != null) menu.SelectLayout(index);
        }

        private void Refresh()
        {
            if (rend == null) return;

            Color c;
            if (isHovered)      c = Color.Lerp(hoverColor, selectedColor, progress);
            else if (isSelected) c = selectedColor;
            else                 c = idleColor;

            rend.GetPropertyBlock(mpb);
            mpb.SetColor(ColorId, c);
            rend.SetPropertyBlock(mpb);
        }
    }
}

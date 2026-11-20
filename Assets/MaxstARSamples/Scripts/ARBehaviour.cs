using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using maxstAR;
using Assets.MaxstAR.Script.Panacea;
using System.Threading.Tasks;

public class ARBehaviour : MonoBehaviour
{
    private bool cameraStartDone = false;

    // Panacea
    private PanaceaDevice panaceaCameraDevice;

    protected void Init()
    {
        BackKeyHandler backKeyHandler = BackKeyHandler.Instance;
    }

    public void OnClickBackButton()
    {
        SceneStackManager.Instance.LoadPrevious();
    }
}
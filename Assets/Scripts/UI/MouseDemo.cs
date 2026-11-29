using UnityEngine;

public class MouseDemo : MonoBehaviour
{
    void Start()
    {
        CursorUnlocked();
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    private void CursorUnlocked()
    {
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
    }
}

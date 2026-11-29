using System;
using System.Windows.Controls;

namespace MotionPad
{
    /// <summary>
    /// A full-size page shown inside the main window (replaces the old pop-up dialogs).
    /// Open it with <see cref="Open"/>; call <see cref="Close"/> when done. The caller gets
    /// <see cref="Closed"/> and then reads the page's result properties.
    /// </summary>
    public class InlinePage : UserControl
    {
        /// <summary>Translation key of the page title shown in the header.</summary>
        public string TitleKey { get; set; }

        /// <summary>True while the page needs the Esc key for itself (e.g. key detection), so the window must not cancel the page.</summary>
        public virtual bool CapturesEscape => false;

        /// <summary>Raised after the page has been removed from the main window.</summary>
        public event Action Closed;

        public void Open(Action onClosed = null)
        {
            if (onClosed != null) Closed += onClosed;
            MainWindow.Instance.ShowSubPage(this);
        }

        private bool _closed;

        protected void Close()
        {
            if (_closed) return; // e.g. cancelled by the user, then again by a finishing background task
            _closed = true;
            MainWindow.Instance.CloseSubPage(this);
            Closed?.Invoke();
        }

        /// <summary>The user pressed Back / Esc, or navigated elsewhere. Default: discard and close.</summary>
        public virtual void OnCancelRequested()
        {
            Close();
        }
    }
}

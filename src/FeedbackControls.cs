using System;
using System.Windows.Forms;
using Sanctum.Status;

namespace SiNiSistar2Trainer
{
    internal sealed class FeedbackButton : Button
    {
        protected override void OnClick(EventArgs e)
        {
            FeedbackSound.Play(true);
            base.OnClick(e);
        }
    }
}

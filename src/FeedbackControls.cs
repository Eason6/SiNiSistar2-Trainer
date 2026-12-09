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

    internal sealed class FeedbackCheckBox : CheckBox
    {
        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            FeedbackSound.Play(Checked);
        }
    }

    internal sealed class FeedbackStepper : NumericUpDown
    {
        public override void UpButton()
        {
            if (Value < Maximum) FeedbackSound.Play(true);
            base.UpButton();
        }

        public override void DownButton()
        {
            if (Value > Minimum) FeedbackSound.Play(true);
            base.DownButton();
        }
    }
}

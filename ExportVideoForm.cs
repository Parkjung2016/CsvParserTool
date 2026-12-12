using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using MediaElement = System.Windows.Controls.MediaElement;
using MediaState = System.Windows.Controls.MediaState;

namespace CSVParserTool
{
    internal sealed class ExportVideoForm : Form
    {
        private const string VideoResourcePrefix = "CSVParserTool.assets.videos.";
        private static readonly Random VideoRandom = new Random();
        private readonly MediaElement video;
        private readonly Action<string> reportWarning;
        private string videoPath;

        public ExportVideoForm(Action<string> reportWarning)
        {
            this.reportWarning = reportWarning;
            Text = "Export 진행 중";
            ClientSize = new Size(576, 364);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = Color.FromArgb(16, 25, 35);

            video = new MediaElement
            {
                LoadedBehavior = MediaState.Manual,
                UnloadedBehavior = MediaState.Close,
                IsMuted = !ToolSettingsStore.ExportVideoSoundEnabled,
                Stretch = System.Windows.Media.Stretch.Uniform
            };
            video.MediaEnded += (_, __) =>
            {
                video.Position = TimeSpan.Zero;
                video.Play();
            };
            video.MediaFailed += (_, e) => PlaybackFailed(e.ErrorException);

            var soundOption = new CheckBox
            {
                Text = "영상 소리 켜기",
                Checked = !video.IsMuted,
                AutoSize = true,
                ForeColor = Color.White,
                Margin = new Padding(14, 0, 14, 0),
                Anchor = AnchorStyles.Left
            };
            soundOption.CheckedChanged += (_, __) =>
            {
                video.IsMuted = !soundOption.Checked;
                ToolSettingsStore.ExportVideoSoundEnabled = soundOption.Checked;
                ToolSettingsStore.Save();
            };

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            layout.Controls.Add(new ElementHost { Dock = DockStyle.Fill, Child = video, Margin = Padding.Empty }, 0, 0);
            layout.Controls.Add(soundOption, 0, 1);
            Controls.Add(layout);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (IsDisposed)
                return;

            try
            {
                var assembly = typeof(ExportVideoForm).Assembly;
                string[] clips = assembly.GetManifestResourceNames()
                    .Where(name => name.StartsWith(VideoResourcePrefix, StringComparison.Ordinal)
                        && name.EndsWith(".mp4", StringComparison.Ordinal))
                    .ToArray();
                if (clips.Length == 0)
                    throw new InvalidOperationException("내장 영상 리소스를 찾을 수 없습니다.");

                // Export video windows are opened on the UI thread.
                string clip = clips[VideoRandom.Next(clips.Length)];
                using (Stream resource = assembly.GetManifestResourceStream(clip)
                    ?? throw new InvalidOperationException("내장 영상 리소스를 찾을 수 없습니다."))
                {
                    // MediaElement opens a file URI. Each window owns its temporary copy.
                    videoPath = Path.Combine(Path.GetTempPath(), $"PJDevDataTool-{Guid.NewGuid():N}.mp4");
                    using (var file = new FileStream(videoPath, FileMode.CreateNew, FileAccess.Write))
                        resource.CopyTo(file);
                }
                video.Source = new Uri(videoPath, UriKind.Absolute);
                video.Play();
            }
            catch (Exception ex)
            {
                PlaybackFailed(ex);
            }
        }

        private void PlaybackFailed(Exception error)
        {
            if (IsDisposed || Disposing)
                return;

            reportWarning?.Invoke("Export 영상을 재생하지 못했습니다: " + error?.Message);
            Close();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && videoPath != null)
            {
                string path = videoPath;
                videoPath = null;
                video.Close();
                video.Source = null;
                try { File.Delete(path); }
                catch (IOException ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
                catch (UnauthorizedAccessException ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
            }

            base.Dispose(disposing);
        }
    }
}

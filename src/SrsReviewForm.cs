using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

// Review window: shows the due words one at a time, reveals the meaning, then grades them.
public class SrsReviewForm : Form
{
    readonly List<KeyValuePair<string, string>> items;
    readonly Action<string> speak;
    int idx;
    int done;
    bool revealed;

    readonly Label lblProgress = new Label();
    readonly Label lblWord = new Label();
    readonly Label lblMeaning = new Label();
    readonly Button btnShow = new Button();
    readonly Button btnAgain = new Button();
    readonly Button btnGood = new Button();
    readonly Button btnEasy = new Button();
    readonly Button btnSpeak = new Button();

    public SrsReviewForm(List<KeyValuePair<string, string>> due, Action<string> speakWord)
    {
        items = due ?? new List<KeyValuePair<string, string>>();
        speak = speakWord;
        Text = "Review";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(620, 380);
        MinimumSize = new Size(520, 340);
        BackColor = Th.Bg;
        ForeColor = Th.UiText;
        Font = new Font("Segoe UI", 10f);
        KeyPreview = true;

        lblProgress.AutoSize = true;
        lblProgress.ForeColor = Th.Dim;
        lblProgress.Location = new Point(24, 18);
        Controls.Add(lblProgress);

        lblWord.AutoSize = true;
        lblWord.MaximumSize = new Size(560, 0);
        lblWord.Font = new Font("Segoe UI", 26f, FontStyle.Bold);
        lblWord.ForeColor = Th.Head;
        lblWord.Location = new Point(24, 56);
        Controls.Add(lblWord);

        lblMeaning.AutoSize = true;
        lblMeaning.MaximumSize = new Size(560, 0);
        lblMeaning.Font = new Font("Segoe UI", 12f);
        lblMeaning.ForeColor = Th.UiText;
        lblMeaning.Location = new Point(24, 130);
        Controls.Add(lblMeaning);

        btnShow.Text = "Show answer";
        btnShow.Size = new Size(160, 38);
        btnShow.Location = new Point(24, 250);
        btnShow.Click += (o, e) => Reveal();
        Controls.Add(btnShow);

        btnSpeak.Text = "\U0001F50A";
        Icons.Apply(btnSpeak, "speaker", 24);
        btnSpeak.Size = new Size(44, 38);
        btnSpeak.Location = new Point(194, 250);
        btnSpeak.Click += (o, e) => { try { if (speak != null && idx < items.Count) speak(items[idx].Key); } catch { } };
        Controls.Add(btnSpeak);

        Btn(btnAgain, "Again", 100, 24, 0);
        Btn(btnGood, "Good", 300, 24, 1);
        Btn(btnEasy, "Easy", 440, 24, 2);

        KeyDown += (o, e) =>
        {
            if (e.KeyCode == Keys.Space) { if (!revealed) Reveal(); else Grade(1); e.Handled = true; }
            else if (e.KeyCode == Keys.D1 || e.KeyCode == Keys.NumPad1) Grade(0);
            else if (e.KeyCode == Keys.D2 || e.KeyCode == Keys.NumPad2) Grade(1);
            else if (e.KeyCode == Keys.D3 || e.KeyCode == Keys.NumPad3) Grade(2);
        };

        Shown += (o, e) => ShowCurrent();
    }

    void Btn(Button b, string text, int x, int y, int grade)
    {
        b.Text = text;
        b.Size = new Size(120, 38);
        b.Location = new Point(x, y);
        b.Visible = false;
        b.Click += (o, e) => Grade(grade);
        Controls.Add(b);
    }

    void ShowCurrent()
    {
        revealed = false;
        lblMeaning.Text = "";
        btnAgain.Visible = btnGood.Visible = btnEasy.Visible = false;
        btnShow.Visible = true;
        if (idx >= items.Count)
        {
            lblProgress.Text = "Done";
            lblWord.Text = done > 0 ? "Reviewed " + done + " word" + (done == 1 ? "" : "s") + "." : "Nothing due right now.";
            lblWord.Font = new Font("Segoe UI", 16f, FontStyle.Bold);
            btnShow.Text = "Close";
            btnShow.Visible = true;
            btnShow.Click += (o, e) => Close();
            return;
        }
        lblWord.Font = new Font("Segoe UI", 26f, FontStyle.Bold);
        lblWord.Text = items[idx].Key;
        lblProgress.Text = "Due: " + (idx + 1) + " of " + items.Count;
        btnShow.Text = "Show answer";
    }

    void Reveal()
    {
        if (idx >= items.Count) { Close(); return; }
        revealed = true;
        var meaning = items[idx].Value;
        lblMeaning.Text = string.IsNullOrWhiteSpace(meaning) ? "(no saved meaning)" : meaning;
        btnShow.Visible = false;
        btnAgain.Visible = btnGood.Visible = btnEasy.Visible = true;
        try { if (speak != null) speak(items[idx].Key); } catch { }
    }

    void Grade(int grade)
    {
        if (idx >= items.Count) return;
        if (!revealed) { Reveal(); return; }
        try { Srs.Grade(items[idx].Key, grade); } catch { }
        if (grade == 0)
        {
            // keep it in this session, at the end of the queue
            items.Add(items[idx]);
        }
        done++;
        idx++;
        ShowCurrent();
    }
}

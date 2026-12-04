using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const int BugReportMenuPage = 32, BugReportLimit = 800, BugReportPageSize = 195;
        int bugReportReviewPage;
        bool bugReportReview, bugReportBusy, bugReportSymbols, bugReportShift = true;
        string bugReportDraft = "", bugReportStatus = "";
        UnityEngine.UI.Text bugReportPreview, bugReportCounter;

        [Serializable] sealed class BugReportPayload
        {
            public string message, version;
        }

        void OpenBugReport()
        {
            bugReportReview = false;
            menuTab = BugReportMenuPage;
            DrawMenuPage();
        }

        void UpdateBugReportText()
        {
            if (bugReportPreview)
            {
                if (bugReportReview)
                {
                    string review = bugReportDraft.Trim();
                    int start = bugReportReviewPage * BugReportPageSize;
                    bugReportPreview.text = review.Substring(start, Mathf.Min(BugReportPageSize, review.Length - start));
                }
                else
                    bugReportPreview.text = bugReportDraft.Length == 0 ? "What happened? Include how to make it happen again." :
                        bugReportDraft.Length > 195 ? "… " + bugReportDraft.Substring(bugReportDraft.Length - 195) : bugReportDraft;
            }
            if (bugReportCounter) bugReportCounter.text = bugReportDraft.Length + " / " + BugReportLimit;
        }

        void EditBugReport(string value, bool erase = false)
        {
            if (bugReportBusy || bugReportReview) return;
            if (erase)
            {
                if (bugReportDraft.Length > 0) bugReportDraft = bugReportDraft.Substring(0, bugReportDraft.Length - 1);
            }
            else if (bugReportDraft.Length + value.Length <= BugReportLimit) bugReportDraft += value;
            UpdateBugReportText();
        }

        void DrawBugReportPage()
        {
            Fill(menuPage, "Report panel", 0, 0, 800, 438, UiInk);
            Label(menuPage, "Report title", bugReportReview ? "Send this bug report?" : "Report a bug", 24, 15, 620, 42, 31, UiCream, FontStyle.Bold);
            UiButton(menuPage, "REPORT BACK", 665, 17, 108, 38, () => {
                if (bugReportReview) bugReportReview = false; else menuTab = 0;
                DrawMenuPage();
            }, display: "Back");
            Label(menuPage, "Destination", "Your text and game version go to the studio’s Discord reports channel. Leave out personal info.", 25, 59, 747, 33, 15, UiMute);
            Fill(menuPage, "Report draft box", 25, 97, 750, 106, new Color32(27,32,37,255));
            bugReportPreview = Label(menuPage, "Report draft", "", 38, 102, 718, 71, 17, UiCream, FontStyle.Normal, TextAnchor.UpperLeft);
            bugReportPreview.supportRichText = false;
            bugReportCounter = Label(menuPage, "Draft count", "", 642, 173, 115, 23, 14, UiMute, FontStyle.Normal, TextAnchor.MiddleRight);
            UpdateBugReportText();
            if (!string.IsNullOrEmpty(bugReportStatus))
                Label(menuPage, "Report status", bugReportStatus, 28, 401, 590, 30, 16, UiCream);

            if (bugReportBusy) return;
            if (bugReportReview)
            {
                int pages = Mathf.CeilToInt((float)bugReportDraft.Trim().Length / BugReportPageSize);
                Label(menuPage, "Review page", "Report page " + (bugReportReviewPage + 1) + " / " + pages, 235, 217, 330, 40, 17, UiMute, FontStyle.Normal, TextAnchor.MiddleCenter);
                if (bugReportReviewPage > 0) UiButton(menuPage, "REPORT PREV", 25, 217, 210, 38, () => { bugReportReviewPage--; DrawMenuPage(); }, display:"Previous");
                if (bugReportReviewPage + 1 < pages) UiButton(menuPage, "REPORT NEXT", 558, 217, 215, 38, () => { bugReportReviewPage++; DrawMenuPage(); }, display:"Next");
                Label(menuPage, "Review version", "Game version " + Application.version, 27, 269, 735, 40, 19, UiMute);
                UiButton(menuPage, "REPORT EDIT", 25, 340, 210, 48, () => { bugReportReview = false; DrawMenuPage(); }, display:"Keep editing");
                UiButton(menuPage, "REPORT SEND", 558, 340, 215, 48, SendBugReport, true, display:"Send report");
                return;
            }
            string keys = bugReportSymbols ? "0123456789.,?!'\":;()-_/+@#&=[]%" :
                bugReportShift ? "QWERTYUIOPASDFGHJKLZXCVBNM" : "qwertyuiopasdfghjklzxcvbnm";
            for (int i = 0; i < keys.Length; i++)
            {
                string key = keys[i].ToString();
                UiButton(menuPage, "REPORT KEY " + i, 25 + (i % 11) * 68, 213 + (i / 11) * 42, 63, 39,
                    () => EditBugReport(key), display: key);
            }
            UiButton(menuPage, "REPORT SYMBOLS", 25, 343, 115, 46, () => { bugReportSymbols = !bugReportSymbols; DrawMenuPage(); }, display: bugReportSymbols ? "Letters" : "123 / !?");
            UiButton(menuPage, "REPORT SHIFT", 146, 343, 87, 46, () => { bugReportShift = !bugReportShift; bugReportSymbols = false; DrawMenuPage(); }, display: bugReportShift ? "abc" : "ABC");
            UiButton(menuPage, "REPORT SPACE", 239, 343, 201, 46, () => EditBugReport(" "), display: "Space");
            UiButton(menuPage, "REPORT ERASE", 446, 343, 151, 46, () => EditBugReport("", true), display: "Backspace");
            UiButton(menuPage, "REPORT REVIEW", 603, 343, 170, 46, () => {
                if (bugReportDraft.Trim().Length < 8) bugReportStatus = "Write at least 8 characters to describe the bug.";
                else { bugReportStatus = ""; bugReportReviewPage = 0; bugReportReview = true; }
                DrawMenuPage();
            }, true, display: "Review");
        }

        void SendBugReport()
        {
            if (bugReportBusy || !bugReportReview || bugReportDraft.Trim().Length < 8) return;
            bugReportBusy = true;
            bugReportStatus = "Sending report…";
            DrawMenuPage();
            StartCoroutine(SubmitBugReport(bugReportDraft.Trim()));
        }

        IEnumerator SubmitBugReport(string draft)
        {
            if (!Uri.TryCreate(RelayAddress(), UriKind.Absolute, out var endpoint) ||
                !(endpoint.Scheme == "wss" || (endpoint.Scheme == "ws" && endpoint.IsLoopback)))
            {
                FinishBugReport(0);
                yield break;
            }
            var url = new UriBuilder(endpoint) {
                Scheme = endpoint.Scheme == "wss" ? "https" : "http", Port = endpoint.IsDefaultPort ? -1 : endpoint.Port,
                Path = "/v1/bug-reports", Query = "", Fragment = ""
            };
            using (var request = new UnityWebRequest(url.Uri.AbsoluteUri, "POST"))
            {
                string body = JsonUtility.ToJson(new BugReportPayload { message = draft, version = Application.version });
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.timeout = 12;
                request.redirectLimit = 0;
                yield return request.SendWebRequest();
                FinishBugReport(request.responseCode);
            }
        }

        void FinishBugReport(long code)
        {
            bugReportBusy = false;
            bugReportReview = false;
            if (code == 201) { bugReportDraft = ""; bugReportStatus = "Report sent. Thanks for helping us fix it."; }
            else if (code == 429) bugReportStatus = "Too many reports right now. Try again in a few minutes.";
            else if (code == 400 || code == 413) bugReportStatus = "That report could not be accepted. Edit it and try again.";
            else if (code == 0 || code == 502) bugReportStatus = "Delivery could not be confirmed. Your draft is still here.";
            else bugReportStatus = "Reports are unavailable right now. Your draft is still here.";
            if (menuTab == BugReportMenuPage && IsMainMenuOpen()) DrawMenuPage();
        }
    }
}

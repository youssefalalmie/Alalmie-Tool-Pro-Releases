# Updates / نظام التحديث

## How it works
1. Every push to `main` builds and tests the installer (`.github/workflows/windows-build.yml`).
2. The **Publish signed release** step creates `update-manifest.json` (build, commit, installer size and SHA-256, release notes), signs it with ECDSA P-256 and uploads it with `Alalmie-Tool-Pro-Setup.exe` to the **public** repository `youssefalalmie/Alalmie-Tool-Pro-Releases` as release `build-<run number>`.
3. The app (`StartupUpdates.cs`) reads the latest release anonymously, verifies the signature with the public key built into the app, downloads the installer, checks its size and SHA-256, then hands off to `Alalmie.Update.exe`, which installs and verifies the installed file hashes.

The source repository stays private. Customers need no GitHub account and no GitHub CLI. Releases do not expire.

## One-time setup
1. Create the public repository `Alalmie-Tool-Pro-Releases` with a README (it must not be empty).
2. Create a fine-grained personal access token limited to that repository with **Contents: Read and write**. Save it in this repository as the Actions secret `RELEASES_TOKEN`.
3. Save the private signing key as the Actions secret `UPDATE_SIGNING_KEY`. Keep an offline backup. Never commit it.
4. Merge pull requests with **Squash and merge** so the release commit contains `docs/update-notes.json`.

## Rotating the signing key
Generate a new P-256 key, update `UpdateKeyX`/`UpdateKeyY` in `StartupUpdates.cs` and `UPDATE_KEY_X`/`UPDATE_KEY_Y` in the workflow, and update the secret. Builds signed with the old key keep accepting updates only while that key signs; ship one release signed with the old key that contains the new public key before switching.

---

## الفكرة باختصار
- مع كل دفع على `main` الـCI يبني الـSetup ويختبره، وبعدين يرفعه مع ملف بيانات موقّع رقميًا إلى مستودع الإصدارات **العام**.
- الأداة تقرأ آخر إصدار بدون أي حساب، وتتحقق من التوقيع وبصمة SHA-256 قبل التثبيت.
- الكود المصدري يفضل **خاص**، والإصدارات لا تنتهي صلاحيتها.
- مفتاح التوقيع الخاص يُحفظ فقط في أسرار GitHub (`UPDATE_SIGNING_KEY`) ومع نسخة احتياطية عندك. لو ضاع المفتاح، النسخ المثبتة عند العملاء لن تقبل تحديثات جديدة.

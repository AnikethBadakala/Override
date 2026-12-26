# Import Guide — Independent Assessments V1.0

## Upload Workflow

1. Navigate to **Assessments** in the left sidebar.
2. Click **Create Assessment**.
3. Select the **Assessment Category** (`mcq`, `code_snippets`, or `scenario_based`).
4. Enter the mandatory **Subject / Topic Name** (free text, up to 150 characters). This name is used for grouping in Assessment History and takes precedence over `suggestedTopic` inside the JSON file.
5. Select a `.json` file matching `assessment.schema.json` (max 2 MB, max 100 questions).
6. Click **Validate & Preview**. The backend validates the entire file and returns metadata without revealing correct answers, reference solutions, or explanations.
7. Click **Upload & Start** to begin Attempt 1 immediately, or **Save Only** to store it in **My Uploaded Assessments**.

## Ownership & Removal

- Uploaded assessments are strictly private to your user account.
- You may start unlimited independent retries; previous attempts are preserved.
- Removing an uploaded assessment hides it from your uploaded list while preserving past attempt results in **Assessment History**.
- Administrative **Reset Learning Data** and **Permanent User Deletion** permanently delete both uploaded assessments and all associated attempt history.

## Security Note

Because learners upload JSON files containing the answer keys themselves, this module is a **self-learning and interview preparation tool**, not a proctored or cheat-proof examination system. OVERRIDE protects answer keys from accidental API exposure during active attempts, but cannot prevent a user from inspecting their own local JSON file.

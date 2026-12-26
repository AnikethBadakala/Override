import type { ReactNode } from 'react';
import { Navigate, Route, Routes, useLocation } from 'react-router-dom';
import { ShieldAlert } from 'lucide-react';
import { AppShell } from '../components/AppShell';
import { LoadingState } from '../components/SharedUI';
import { AdminPage } from '../features/admin/AdminPage';
import { AssessmentsPage } from '../features/assessments/AssessmentsPage';
import { AssessmentAttemptPage } from '../features/assessments/AssessmentAttemptPage';
import { AssessmentPromptGeneratorPage } from '../features/assessments/AssessmentPromptGeneratorPage';
import { AssessmentResultPage } from '../features/assessments/AssessmentResultPage';
import { AuthPage } from '../features/auth/AuthPage';
import { BookmarksPage } from '../features/bookmarks/BookmarksPage';
import { DashboardPage } from '../features/dashboard/DashboardPage';
import { LibraryPage } from '../features/library/LibraryPage';
import { MyLearningPage } from '../features/my-learning/MyLearningPage';
import { ProjectLabPage } from '../features/projects/ProjectLabPage';
import { ProjectWorkspacePage } from '../features/projects/ProjectWorkspacePage';
import { ReferenceLibraryPage } from '../features/references/ReferenceLibraryPage';
import { ReferenceReaderPage } from '../features/references/ReferenceReaderPage';
import { LearningWorkspacePage } from '../features/workspace/LearningWorkspacePage';
import { AppRefreshProvider, useAppRefresh } from '../lib/appRefresh';
import { useAuth } from '../lib/auth';

function RequireAuth({ children }: { children: ReactNode }) {
  const { loading, appUser } = useAuth();
  const location = useLocation();

  if (loading) {
    return (
      <div style={{ minHeight: '100vh', display: 'grid', placeItems: 'center' }}>
        <LoadingState label="Checking your session..." />
      </div>
    );
  }

  if (!appUser) {
    return <Navigate to="/login" state={{ from: location }} replace />;
  }

  return <>{children}</>;
}

function RequireAdmin({ children }: { children: ReactNode }) {
  const { isAdmin } = useAuth();

  if (!isAdmin) {
    return (
      <div
        className="bento-card"
        style={{ padding: '2rem', maxWidth: 520, margin: '2rem auto', textAlign: 'center' }}
      >
        <ShieldAlert
          size={32}
          style={{ marginBottom: '0.75rem', opacity: 0.75 }}
          aria-hidden="true"
        />
        <h1 style={{ fontSize: '1.25rem', marginBottom: '0.5rem' }}>Admin access required</h1>
        <p style={{ color: 'var(--color-text-secondary)', fontSize: '0.92rem' }}>
          This area is restricted to verified administrators. Your account currently has Learner access.
        </p>
      </div>
    );
  }

  return <>{children}</>;
}

function ProtectedRoutes() {
  const { refreshEpoch } = useAppRefresh();
  return (
    <AppShell>
      <Routes key={refreshEpoch}>
        <Route path="/" element={<DashboardPage />} />
        <Route path="/library" element={<LibraryPage />} />
        <Route path="/workspace" element={<LearningWorkspacePage />} />
        <Route path="/workspace/:topicId" element={<LearningWorkspacePage />} />
        <Route path="/references" element={<ReferenceLibraryPage />} />
        <Route path="/references/:id" element={<ReferenceReaderPage />} />
        <Route path="/projects" element={<ProjectLabPage />} />
        <Route path="/projects/:projectId" element={<ProjectWorkspacePage />} />
        <Route path="/assessments" element={<AssessmentsPage />} />
        <Route path="/assessments/prompts" element={<AssessmentPromptGeneratorPage />} />
        <Route path="/assessments/attempts/:attemptId" element={<AssessmentAttemptPage />} />
        <Route path="/assessments/attempts/:attemptId/result" element={<AssessmentResultPage />} />
        <Route path="/bookmarks" element={<BookmarksPage />} />
        <Route path="/my-learning" element={<MyLearningPage />} />
        <Route
          path="/admin"
          element={
            <RequireAdmin>
              <AdminPage />
            </RequireAdmin>
          }
        />
        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </AppShell>
  );
}

export function App() {
  return (
    <AppRefreshProvider>
      <Routes>
        {/* Single utility login route (not a primary sidebar item) */}
        <Route path="/login" element={<AuthPage />} />

        {/* Protected application shell */}
        <Route
          path="/*"
          element={
            <RequireAuth>
              <ProtectedRoutes />
            </RequireAuth>
          }
        />
      </Routes>
    </AppRefreshProvider>
  );
}

export default App;

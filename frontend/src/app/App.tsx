import { Navigate, Route, Routes } from 'react-router-dom';
import { AppShell } from '../components/shell/AppShell';
import { AdminPage } from '../features/admin/AdminPage';
import { DashboardPage } from '../features/dashboard/DashboardPage';
import { LibraryPage } from '../features/library/LibraryPage';
import { MyLearningPage } from '../features/my-learning/MyLearningPage';
import { LearningWorkspacePage } from '../features/workspace/LearningWorkspacePage';

export function App() {
  return (
    <AppShell>
      <Routes>
        <Route path="/" element={<DashboardPage />} />
        <Route path="/library" element={<LibraryPage />} />
        <Route path="/workspace" element={<LearningWorkspacePage />} />
        <Route path="/workspace/:topicId" element={<LearningWorkspacePage />} />
        <Route path="/my-learning" element={<MyLearningPage />} />
        <Route path="/admin" element={<AdminPage />} />
        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </AppShell>
  );
}

export default App;

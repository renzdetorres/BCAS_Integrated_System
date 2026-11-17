import { useSession } from "../context/SessionContext.jsx";
import ApplicantDashboardPage from "./ApplicantDashboardPage.jsx";
import AdminDashboardPage from "./AdminDashboardPage.jsx";
import AcademicHeadDashboardPage from "./AcademicHeadDashboardPage.jsx";
import SupportStaffDashboardPage from "./SupportStaffDashboardPage.jsx";
import AccountingDashboardPage from "./AccountingDashboardPage.jsx";
import PortalPage from "./PortalPage.jsx";

// RequireAuth guarantees session is set before this renders. Applicant gets
// its own dashboard (BISAASS-14), Admin gets its own analytics dashboard
// (BISAASS-27), Evaluator gets its own queue/evaluations dashboard
// (BISAASS-41), Academic Head gets its own decision-queue-plus-oversight
// dashboard (BISAASS-47), Support Staff gets its own document-verification
// landing dashboard (BISAASS-51); every other staff role lands on the
// generic staff portal until they have a dedicated one built.
export default function PortalRouter() {
  const { session } = useSession();
  if (session.role === "Applicant") return <ApplicantDashboardPage />;
  if (session.role === "Admin") return <AdminDashboardPage />;
  // The Evaluator's dashboard is the Admin's, minus the Admin-only parts; the old screening queue is its own page.
  if (session.role === "Evaluator") return <AdminDashboardPage />;
  if (session.role === "AcademicHead") return <AcademicHeadDashboardPage />;
  if (session.role === "SupportStaff") return <SupportStaffDashboardPage />;
  if (session.role === "Accounting") return <AccountingDashboardPage />;
  return <PortalPage />;
}

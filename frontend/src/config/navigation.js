import { DEPARTMENT_OPTIONS } from "./departments.js";

// Sidebar nav per role, grouped by actual area of work (not alphabetically),
// built strictly from routes already registered in App.jsx. A group with a
// section title is a dropdown; a page that stands alone has no title and is a
// plain link. These items are also the page keys Role Access blocks (see
// config/access.js), so removing one here changes what can be blocked.
export const NAV_ITEMS_BY_ROLE = {
  Applicant: [
    { section: null, items: [{ to: "/portal", label: "Dashboard", icon: "home", end: true }] },
    {
      section: "My Application",
      icon: "doc",
      items: [
        { to: "/applications", label: "Admission Application", icon: "doc" },
        { to: "/applications/history", label: "Application History", icon: "history" },
        { to: "/application-tracking", label: "Tracking & Documents", icon: "track" },
      ],
    },
    { section: null, items: [{ to: "/scholarships", label: "Scholarship Application", icon: "award" }] },
    {
      section: "Entrance Exam",
      icon: "calendar",
      items: [
        { to: "/payment", label: "Payment", icon: "clipboard" },
        { to: "/exam-schedule", label: "Exam Schedule", icon: "calendar" },
        { to: "/exam-permit", label: "Exam Permit", icon: "ticket" },
        { to: "/exam-result", label: "Exam Result", icon: "chart" },
      ],
    },
    { section: null, items: [{ to: "/interview", label: "Interview & Result", icon: "users" }] },
    {
      section: "Communications",
      icon: "message",
      items: [
        { to: "/announcements", label: "Announcements", icon: "bell" },
        { to: "/inquiries", label: "Inquiries", icon: "message" },
      ],
    },
  ],
  Admin: [
    { section: null, items: [{ to: "/portal", label: "Dashboard", icon: "grid", end: true }] },
    {
      // Each department opens the Applications list filtered to it. `query`
      // makes the link active only while that filter is applied (see
      // Sidebar's isItemActive), so it never double-highlights with
      // Applications itself.
      section: "Departments",
      icon: "bookmark",
      variant: "categories",
      items: DEPARTMENT_OPTIONS.map((department) => ({
        to: "/admin/applications",
        query: { department },
        label: department,
      })),
    },
    {
      section: "Admissions",
      icon: "doc",
      items: [
        { to: "/admin/applications", label: "Applications", icon: "doc" },
        { to: "/admin/applicant-records", label: "Applicant Records", icon: "users" },
        { to: "/admin/reservations", label: "Reservations", icon: "bookmark" },
        { to: "/admin/admission-slots", label: "Admission Slots", icon: "bookmark" },
        { to: "/admin/payments", label: "Payments", icon: "clipboard" },
        { to: "/admin/records", label: "Records", icon: "clipboard" },
        { to: "/admin/archive", label: "Archives", icon: "archive" },
      ],
    },
    {
      section: "Documents",
      icon: "folder",
      items: [
        { to: "/admin/document-verification", label: "Document Verification", icon: "folder" },
        { to: "/admin/document-archive", label: "Document Archive", icon: "archive" },
        { to: "/admin/documents", label: "Document Log", icon: "history" },
      ],
    },
    {
      section: "Entrance Exam",
      icon: "calendar",
      items: [
        { to: "/admin/exam-schedules", label: "Exam Schedules", icon: "calendar" },
        { to: "/admin/exam-permits", label: "Exam Permits", icon: "ticket" },
        { to: "/admin/exam-roster", label: "Exam Roster", icon: "clipboard" },
        { to: "/admin/exam-results", label: "Exam Results", icon: "chart" },
        { to: "/admin/exam-requests", label: "Retake & Appeals", icon: "send" },
        { to: "/admin/interviews", label: "Interviews & Results", icon: "users" },
      ],
    },
    {
      section: "Scholarships",
      icon: "award",
      items: [
        { to: "/admin/scholarships", label: "Scholarships", icon: "award" },
        { to: "/admin/scholarship-slots", label: "Scholarship Slots", icon: "award" },
        { to: "/admin/scholarship-screening", label: "Screening", icon: "clipboard" },
        { to: "/admin/scholarship-pipeline", label: "Exam & Grantees", icon: "chart" },
      ],
    },
    {
      section: "Communications",
      icon: "message",
      items: [
        { to: "/admin/announcements", label: "Announcements", icon: "bell" },
        { to: "/staff/inquiries", label: "Inquiries", icon: "message" },
      ],
    },
    {
      section: "Reports",
      icon: "chart",
      items: [
        { to: "/admin/analytics", label: "Analytics", icon: "trend-up" },
        { to: "/admin/reports", label: "Reports", icon: "chart" },
      ],
    },
    {
      section: "Administration",
      icon: "settings",
      items: [
        { to: "/admin/users", label: "Account Management", icon: "users" },
        { to: "/admin/audit-logs", label: "Activity Log", icon: "history" },
        { to: "/admin/access", label: "Role Access", icon: "lock" },
      ],
    },
  ],
  Evaluator: [
    { section: null, items: [{ to: "/portal", label: "Dashboard", icon: "grid", end: true }] },
    {
      section: "Admissions",
      icon: "doc",
      items: [
        { to: "/evaluator/applications", label: "Applications", icon: "doc" },
        { to: "/evaluator/exam-results", label: "Exam Results", icon: "chart" },
      ],
    },
    {
      section: "Documents",
      icon: "folder",
      items: [
        { to: "/evaluator/documents", label: "Document Verification", icon: "folder" },
        { to: "/evaluator/documents/archive", label: "Document Archive", icon: "archive" },
      ],
    },
    {
      section: "Scholarships",
      icon: "award",
      items: [
        { to: "/evaluator/scholarship-screening", label: "Screening", icon: "clipboard" },
        { to: "/evaluator/scholarship-slots", label: "Scholarship Slots", icon: "award" },
        { to: "/evaluator/scholarship-pipeline", label: "Scholarship Grantees", icon: "chart" },
      ],
    },
    { section: null, items: [{ to: "/announcements", label: "Announcements", icon: "bell" }] },
  ],
  AcademicHead: [
    { section: null, items: [{ to: "/portal", label: "Dashboard", icon: "home", end: true }] },
    { section: null, items: [{ to: "/academic-head/interviews", label: "Interviews & Results", icon: "users" }] },
    {
      section: "Scholarships",
      icon: "award",
      items: [
        { to: "/academic-head/scholarships", label: "Scholarships", icon: "award" },
        { to: "/academic-head/scholarship-pipeline", label: "Exam & Grantees", icon: "chart" },
      ],
    },
    { section: null, items: [{ to: "/academic-head/announcements", label: "Announcements", icon: "bell" }] },
    { section: null, items: [{ to: "/academic-head/reports", label: "Reports", icon: "chart" }] },
  ],
  Accounting: [
    { section: null, items: [{ to: "/portal", label: "Dashboard", icon: "home", end: true }] },
    { section: null, items: [{ to: "/accounting/payments", label: "Payment Verification", icon: "clipboard" }] },
    { section: null, items: [{ to: "/announcements", label: "Announcements", icon: "bell" }] },
  ],
  SupportStaff: [
    { section: null, items: [{ to: "/portal", label: "Dashboard", icon: "home", end: true }] },
    {
      section: "Entrance Exam",
      icon: "calendar",
      items: [
        { to: "/support-staff/exam-permits", label: "Exam Permits", icon: "ticket" },
        { to: "/support-staff/exam-roster", label: "Exam Roster", icon: "clipboard" },
        { to: "/support-staff/exam-results", label: "Exam Results", icon: "chart" },
      ],
    },
    { section: null, items: [{ to: "/support-staff/applicants", label: "Applicant Records", icon: "users" }] },
    {
      section: "Communications",
      icon: "message",
      items: [
        { to: "/staff/inquiries", label: "Inquiries", icon: "message" },
        { to: "/announcements", label: "Announcements", icon: "bell" },
      ],
    },
  ],
};

// The profile dropdown's own menu (TopBar), separate from primary sidebar
// nav - account-level settings live here for every role instead of
// competing for space with the actual work the sidebar is for.
const APPEARANCE_MENU_ITEM = { to: "/appearance", label: "Appearance", icon: "sun" };

export const PROFILE_MENU_BY_ROLE = {
  Applicant: [
    { to: "/profile", label: "Profile", icon: "user" },
    { to: "/settings", label: "Settings", icon: "settings" },
  ],
  // Applicants change Appearance and layout under Settings (a tab beside Password and Notifications); every other role has this page.
  Admin: [
    { to: "/admin/notification-settings", label: "Notification Settings", icon: "mail" },
    { to: "/admin/settings", label: "System Settings", icon: "settings" },
    APPEARANCE_MENU_ITEM,
  ],
  Evaluator: [{ to: "/evaluator/settings", label: "Settings", icon: "settings" }, APPEARANCE_MENU_ITEM],
  AcademicHead: [{ to: "/academic-head/settings", label: "Settings", icon: "settings" }, APPEARANCE_MENU_ITEM],
  SupportStaff: [{ to: "/support-staff/settings", label: "Settings", icon: "settings" }, APPEARANCE_MENU_ITEM],
  Accounting: [{ to: "/accounting/settings", label: "Settings", icon: "settings" }, APPEARANCE_MENU_ITEM],
};

export const ROLE_LABELS = {
  Applicant: "Applicant Portal",
  Admin: "Admin / Registrar Portal",
  Evaluator: "Evaluator Portal",
  AcademicHead: "Academic Head Portal",
  SupportStaff: "Support Staff Portal",
  Accounting: "Accounting Portal",
};

// Same roles, without "Portal" - for compact spots like the TopBar's role
// tag where the sidebar's fuller label would wrap or crowd the user menu.
export const ROLE_SHORT_LABELS = {
  Applicant: "Applicant",
  Admin: "Admin / Registrar",
  Evaluator: "Evaluator",
  AcademicHead: "Academic Head",
  SupportStaff: "Support Staff",
  Accounting: "Accounting",
};

/** Where the applications list lives for a staff role: Admins and Evaluators each have their own route. */
export function applicationsBasePath(role) {
  return role === "Evaluator" ? "/evaluator/applications" : "/admin/applications";
}

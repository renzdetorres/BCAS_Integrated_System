import { useEffect, useLayoutEffect, useRef, useState } from "react";
import { Link, useLocation } from "react-router-dom";
import Icon from "../ui/Icon.jsx";
import BcasSeal from "../ui/BcasSeal.jsx";
import { useSession } from "../../context/SessionContext.jsx";
import { NAV_ITEMS_BY_ROLE, ROLE_LABELS } from "../../config/navigation.js";
import "./Sidebar.css";

// Every page wraps itself in its own <AppLayout> rather than sharing one
// persistent layout route, so the sidebar's scrollable <nav> is a brand
// new DOM node on every navigation - it would otherwise reset to the top
// each time you click a link. Module-scoped (not component state) so it
// survives that remount within the tab; restored via useLayoutEffect so
// it's set before paint, not as a visible jump after.
let savedScrollTop = 0;

// Which titled sections are open. Module-scoped for the same reason: the sidebar is rebuilt on every
// navigation, and a section you opened should still be open on the next page.
const openSections = new Set();
const sectionKey = (role, section) => `${role}:${section}`;

function matchesPath(item, pathname) {
  if (item.end) return pathname === item.to;
  return pathname === item.to || pathname.startsWith(`${item.to}/`);
}

function matchesQuery(item, searchParams) {
  return Object.entries(item.query).every(([key, value]) => searchParams.get(key) === value);
}

/**
 * A link with a `query` (e.g. a department view of Applications) is active
 * only while its filter is applied. A plain link sharing that path yields
 * to it, so /admin/applications?department=College highlights "College",
 * not "Applications" too.
 */
function isItemActive(item, allItems, location, searchParams) {
  if (!matchesPath(item, location.pathname)) return false;
  if (item.query) return matchesQuery(item, searchParams);
  return !allItems.some(
    (other) => other.query && other.to === item.to && matchesQuery(other, searchParams),
  );
}

export default function Sidebar({ role, isOpen, onNavigate }) {
  const { blockedFeatures } = useSession();
  // Pages an Admin switched off for this role disappear from the menu.
  const groups = (NAV_ITEMS_BY_ROLE[role] ?? [])
    .map((group) => ({
      ...group,
      items: group.items.filter((item) => !blockedFeatures.includes(item.to)),
    }))
    .filter((group) => group.items.length > 0);
  const subtitle = ROLE_LABELS[role] ?? "Portal";
  const navRef = useRef(null);
  const location = useLocation();
  const searchParams = new URLSearchParams(location.search);
  const allItems = groups.flatMap((group) => group.items);

  // Section titles are the menu: a section's links show when its title is opened. The section holding the
  // page you are on opens by itself, so "you are here" is never hidden.
  // A group left with a single link (some pages may be switched off) is shown as that link, not as a dropdown.
  const isDropdown = (group) => Boolean(group.section) && group.items.length > 1;
  const activeGroup = groups.find(
    (group) => isDropdown(group) && group.items.some((item) => isItemActive(item, allItems, location, searchParams)),
  );
  const activeKey = activeGroup ? sectionKey(role, activeGroup.section) : null;
  const [open, setOpen] = useState(() => {
    if (activeKey) openSections.add(activeKey);
    return new Set(openSections);
  });
  useEffect(() => {
    if (!activeKey) return;
    openSections.add(activeKey);
    setOpen((current) => (current.has(activeKey) ? current : new Set(openSections)));
  }, [activeKey]);

  function toggleSection(key) {
    if (openSections.has(key)) openSections.delete(key);
    else openSections.add(key);
    setOpen(new Set(openSections));
  }

  function renderLinks(group) {
    return group.items.map((item) => {
      const active = isItemActive(item, allItems, location, searchParams);
      const search = item.query ? `?${new URLSearchParams(item.query)}` : "";
      return (
        <Link
          key={`${item.to}${search}`}
          to={{ pathname: item.to, search }}
          onClick={onNavigate}
          aria-current={active ? "page" : undefined}
          className={"sidebar-link" + (active ? " sidebar-link-active" : "")}
        >
          {item.icon ? (
            <Icon name={item.icon} size={18} className="sidebar-link-icon" />
          ) : (
            <span className="sidebar-link-bullet" aria-hidden="true" />
          )}
          <span className="sidebar-link-label">{item.label}</span>
          {group.variant === "categories" && (
            <Icon name="chevron-right" size={14} className="sidebar-link-chevron" />
          )}
        </Link>
      );
    });
  }

  useLayoutEffect(() => {
    if (navRef.current) {
      navRef.current.scrollTop = savedScrollTop;
    }
  }, []);

  return (
    <aside className={`sidebar ${isOpen ? "sidebar-open" : ""}`}>
      <div className="sidebar-brand">
        <span className="sidebar-brand-seal">
          <BcasSeal size={44} />
        </span>
        <div className="sidebar-brand-text">
          <span className="sidebar-brand-mark">
            BCAS<span className="sidebar-brand-dot">.</span>
          </span>
          <span className="sidebar-brand-subtitle">{subtitle}</span>
        </div>
      </div>
      <nav
        className="sidebar-nav"
        ref={navRef}
        onScroll={(event) => {
          savedScrollTop = event.currentTarget.scrollTop;
        }}
      >
        {groups.map((group, index) => {
          const key = isDropdown(group) ? sectionKey(role, group.section) : null;
          const isOpen = key !== null && open.has(key);
          const holdsActive = group === activeGroup;
          const panelId = `sidebar-section-${index}`;
          return (
            <div
              className={`sidebar-group${group.variant ? ` sidebar-group-${group.variant}` : ""}${key ? " sidebar-group-titled" : ""}`}
              key={group.section ?? `ungrouped-${index}`}
            >
              {key ? (
                <>
                  <button
                    type="button"
                    className={"sidebar-group-toggle" + (isOpen ? " is-open" : "")}
                    aria-expanded={isOpen}
                    aria-controls={panelId}
                    onClick={() => toggleSection(key)}
                  >
                    <Icon name={group.icon} size={18} className="sidebar-link-icon" />
                    <span className="sidebar-group-title">{group.section}</span>
                    {holdsActive && !isOpen && <span className="sidebar-group-pip" aria-hidden="true" />}
                    <Icon name="chevron" size={14} className="sidebar-group-chevron" />
                  </button>
                  <div className="sidebar-group-panel" id={panelId} data-open={isOpen}>
                    <div className="sidebar-group-items">{renderLinks(group)}</div>
                  </div>
                </>
              ) : (
                renderLinks(group)
              )}
            </div>
          );
        })}
      </nav>
    </aside>
  );
}

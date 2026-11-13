import React, { Suspense, useState } from "react";

// Remote Micro Frontends via Module Federation
// @ts-expect-error Remote module is exposed by the attendee micro-frontend at runtime.
const AttendeeApp = React.lazy(() => import("attendeeApp/AttendeeApp"));
// @ts-expect-error Remote module is exposed by the admin micro-frontend at runtime.
const AdminApp = React.lazy(() => import("adminApp/AdminApp"));

type UserRole = "Attendee" | "Admin";

interface LoginResponse {
  token: string;
  fullName: string;
  email: string;
  role: UserRole;
}

type AuthMode = "login" | "register";

export function App() {
  const [token, setToken] = useState<string>(
    () => localStorage.getItem("token") || "",
  );
  const [userEmail, setUserEmail] = useState<string>(
    () => localStorage.getItem("userEmail") || "",
  );
  const [userFullName, setUserFullName] = useState<string>(
    () => localStorage.getItem("userFullName") || "",
  );
  const [role, setRole] = useState<UserRole | null>(() => {
    const savedRole = localStorage.getItem("role");
    return savedRole === "Admin" || savedRole === "Attendee" ? savedRole : null;
  });
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [fullName, setFullName] = useState("");
  const [authMode, setAuthMode] = useState<AuthMode>("login");
  const [loginError, setLoginError] = useState("");
  const [isSubmitting, setIsSubmitting] = useState(false);

  const authenticate = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setLoginError("");
    setIsSubmitting(true);

    try {
      const response = await fetch(
        authMode === "register" ? "/api/auth/register" : "/api/auth/login",
        {
        method: "POST",
        headers: { "Content-Type": "application/json" },
          body: JSON.stringify(
            authMode === "register"
              ? { fullName, email, password }
              : { email, password },
          ),
        },
      );

      const data: unknown = await response.json();
      if (!response.ok) {
        const message =
          typeof data === "object" &&
          data !== null &&
          "message" in data &&
          typeof data.message === "string"
            ? data.message
            : authMode === "register"
              ? "Unable to create your account."
              : "Unable to sign in. Check your email and password.";
        throw new Error(message);
      }

      if (
        typeof data !== "object" ||
        data === null ||
        !("token" in data) ||
        typeof data.token !== "string" ||
        !("fullName" in data) ||
        typeof data.fullName !== "string" ||
        !("email" in data) ||
        typeof data.email !== "string" ||
        !("role" in data) ||
        (data.role !== "Admin" && data.role !== "Attendee")
      ) {
        throw new Error("The server returned an invalid authentication response.");
      }

      const loginData = data as LoginResponse;
      localStorage.setItem("token", loginData.token);
      localStorage.setItem("userFullName", loginData.fullName);
      localStorage.setItem("userEmail", loginData.email);
      localStorage.setItem("role", loginData.role);
      setToken(loginData.token);
      setUserFullName(loginData.fullName);
      setUserEmail(loginData.email);
      setRole(loginData.role);
      setPassword("");
      setFullName("");
    } catch (error: unknown) {
      setLoginError(
        error instanceof Error
          ? error.message
          : "Unable to sign in. Please try again.",
      );
    } finally {
      setIsSubmitting(false);
    }
  };

  const logout = () => {
    setToken("");
    setUserFullName("");
    setUserEmail("");
    setRole(null);
    localStorage.removeItem("token");
    localStorage.removeItem("userFullName");
    localStorage.removeItem("userEmail");
    localStorage.removeItem("role");
  };

  const portalLabel = role === "Admin" ? "Admin Operations" : "Attendee Portal";

  return (
    <div
      style={{
        minHeight: "100vh",
        background: role === "Admin" ? "#0f172a" : "#f8fafc",
      }}
    >
      <nav
        style={{
          background: "#020617",
          color: "#f8fafc",
          padding: "12px 24px",
          display: "flex",
          justifyContent: "space-between",
          alignItems: "center",
          borderBottom: "1px solid #1e293b",
        }}
      >
        <span style={{ fontWeight: "bold", fontSize: "18px", color: "#38bdf8" }}>
          EventPulse
        </span>
        {token && role && (
          <div
            style={{
              display: "flex",
              alignItems: "center",
              gap: "16px",
              fontSize: "13px",
            }}
          >
            <span style={{ color: "#38bdf8", fontWeight: 600 }}>
              {portalLabel}
            </span>
            <span style={{ color: "#94a3b8" }}>
              {userEmail}
            </span>
            <button type="button" onClick={logout} style={actionBtnStyle}>
              Sign Out
            </button>
          </div>
        )}
      </nav>

      <main
        style={{
          padding: token && role ? "24px" : "48px 24px",
          maxWidth: token && role ? "none" : "440px",
          margin: token && role ? "0" : "48px auto",
        }}
      >
        {token && role ? (
          <Suspense
            fallback={
              <div
                style={{
                  color: role === "Admin" ? "#94a3b8" : "#64748b",
                  textAlign: "center",
                  padding: "40px",
                }}
              >
                Loading {portalLabel.toLowerCase()}...
              </div>
            }
          >
            {role === "Admin" ? (
              <AdminApp token={token} apiBaseUrl="" />
            ) : (
              <AttendeeApp
                token={token}
                attendeeName={userFullName}
                attendeeEmail={userEmail}
                apiBaseUrl=""
              />
            )}
          </Suspense>
        ) : (
          <section style={loginCardStyle}>
            <h1 style={loginTitleStyle}>Welcome to EventPulse</h1>
            <p style={loginDescriptionStyle}>
              {authMode === "register"
                ? "Create an attendee account to book conference sessions."
                : "Sign in to continue to your event portal."}
            </p>
            <form onSubmit={authenticate} style={{ display: "grid", gap: "16px" }}>
              {authMode === "register" && (
                <label style={fieldLabelStyle}>
                  Full name
                  <input
                    type="text"
                    name="fullName"
                    autoComplete="name"
                    required
                    value={fullName}
                    onChange={(event) => setFullName(event.target.value)}
                    style={inputStyle}
                  />
                </label>
              )}
              <label style={fieldLabelStyle}>
                Email
                <input
                  type="email"
                  name="email"
                  autoComplete="email"
                  required
                  value={email}
                  onChange={(event) => setEmail(event.target.value)}
                  style={inputStyle}
                />
              </label>
              <label style={fieldLabelStyle}>
                Password
                <input
                  type="password"
                  name="password"
                  autoComplete={authMode === "register" ? "new-password" : "current-password"}
                  required
                  value={password}
                  onChange={(event) => setPassword(event.target.value)}
                  style={inputStyle}
                />
              </label>
              {loginError && (
                <p role="alert" style={loginErrorStyle}>
                  {loginError}
                </p>
              )}
              <button
                type="submit"
                disabled={isSubmitting}
                style={{
                  ...submitBtnStyle,
                  opacity: isSubmitting ? 0.7 : 1,
                  cursor: isSubmitting ? "wait" : "pointer",
                }}
              >
                {isSubmitting
                  ? authMode === "register"
                    ? "Creating account..."
                    : "Signing in..."
                  : authMode === "register"
                    ? "Create Account"
                    : "Sign In"}
              </button>
            </form>
            <p style={authModeToggleStyle}>
              {authMode === "register"
                ? "Already have an account?"
                : "New to EventPulse?"}{" "}
              <button
                type="button"
                disabled={isSubmitting}
                onClick={() => {
                  setAuthMode(authMode === "login" ? "register" : "login");
                  setLoginError("");
                }}
                style={authModeToggleButtonStyle}
              >
                {authMode === "register" ? "Sign in" : "Create account"}
              </button>
            </p>
          </section>
        )}
      </main>
    </div>
  );
}

export default App;

const actionBtnStyle = {
  background: "#2563eb",
  color: "#ffffff",
  border: "none",
  padding: "7px 12px",
  borderRadius: "4px",
  cursor: "pointer",
  fontSize: "12px",
  fontWeight: 600,
};

const loginCardStyle = {
  background: "#ffffff",
  border: "1px solid #e2e8f0",
  borderRadius: "12px",
  padding: "32px",
  boxShadow: "0 16px 40px rgba(15, 23, 42, 0.08)",
};

const loginTitleStyle = {
  margin: "0 0 8px",
  color: "#0f172a",
  fontSize: "26px",
  fontWeight: 700,
  letterSpacing: "-0.5px",
};

const loginDescriptionStyle = {
  margin: "0 0 24px",
  color: "#64748b",
  fontSize: "14px",
};

const fieldLabelStyle = {
  display: "grid",
  gap: "6px",
  color: "#334155",
  fontSize: "13px",
  fontWeight: 600,
};

const inputStyle = {
  width: "100%",
  boxSizing: "border-box" as const,
  padding: "10px 12px",
  border: "1px solid #cbd5e1",
  borderRadius: "6px",
  background: "#ffffff",
  color: "#0f172a",
  fontSize: "14px",
};

const loginErrorStyle = {
  margin: 0,
  padding: "10px 12px",
  borderRadius: "6px",
  background: "#fef2f2",
  color: "#b91c1c",
  fontSize: "13px",
};

const submitBtnStyle = {
  border: "none",
  borderRadius: "6px",
  background: "#2563eb",
  color: "#ffffff",
  padding: "11px 16px",
  fontSize: "14px",
  fontWeight: 600,
};

const authModeToggleStyle = {
  margin: "20px 0 0",
  color: "#64748b",
  fontSize: "13px",
  textAlign: "center" as const,
};

const authModeToggleButtonStyle = {
  border: "none",
  padding: 0,
  background: "transparent",
  color: "#2563eb",
  font: "inherit",
  fontWeight: 600,
  cursor: "pointer",
};

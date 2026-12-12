import React, { useEffect, useState } from "react";
import ReactDOM from "react-dom/client";
import { getBridge } from "./bridge";
import { ClientApp } from "./entries/ClientApp";
import { PluginDrawer } from "./entries/PluginDrawer";
import { PluginStudio } from "./entries/PluginStudio";
import "./styles/theme.css";

function Root() {
  const bridge = getBridge();
  const [theme, setTheme] = useState<"dark" | "light">(() => {
    try {
      const saved = localStorage.getItem("prena-theme");
      if (saved === "light" || saved === "dark") return saved;
    } catch {
      // ignore storage errors
    }
    return "dark";
  });

  useEffect(() => {
    document.documentElement.setAttribute("data-theme", theme);
    try {
      localStorage.setItem("prena-theme", theme);
    } catch {
      // ignore
    }
  }, [theme]);

  const toggleTheme = () => setTheme((prev) => (prev === "dark" ? "light" : "dark"));

  if (bridge.capabilities.hostType === "plugin-drawer") {
    return <PluginDrawer bridge={bridge} theme={theme} onToggleTheme={toggleTheme} />;
  }
  if (bridge.capabilities.hostType === "plugin-studio") {
    return <PluginStudio bridge={bridge} theme={theme} onToggleTheme={toggleTheme} />;
  }
  return <ClientApp bridge={bridge} theme={theme} onToggleTheme={toggleTheme} />;
}

ReactDOM.createRoot(document.getElementById("root") as HTMLElement).render(
  <React.StrictMode>
    <Root />
  </React.StrictMode>
);

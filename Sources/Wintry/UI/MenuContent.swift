import SwiftUI

struct MenuContent: View {
    @Bindable var model: AppModel
    @Environment(\.openSettings) private var openSettings
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            header
                .padding(.horizontal, 16)
                .padding(.top, 14)
                .padding(.bottom, 12)

            LazyVGrid(columns: [GridItem(.flexible(), spacing: 8), GridItem(.flexible(), spacing: 8)], spacing: 8) {
                FeatureTile(title: "Snow", symbol: "snowflake", isOn: $model.settings.snow.enabled)
                FeatureTile(title: "Menu Bar Lights", symbol: "lightbulb.2", isOn: $model.settings.menuBarLights.enabled)
                FeatureTile(title: "Dock Lights", symbol: "dock.rectangle", isOn: dockLights,
                            note: model.settings.dockLights.enabled && !dockAccess ? "Needs access" : nil)
                FeatureTile(title: "Pointer", symbol: "sparkles", isOn: $model.settings.pointer.enabled)
            }
            .padding(.horizontal, 12)
            .disabled(model.isPaused)
            .opacity(model.isPaused ? 0.45 : 1)

            VStack(alignment: .leading, spacing: 12) {
                VStack(alignment: .leading, spacing: 4) {
                    Text("Snowfall").font(.caption).foregroundStyle(.secondary)
                    Slider(value: $model.settings.snow.amount, in: 0...1) {
                        EmptyView()
                    } minimumValueLabel: {
                        Image(systemName: "snowflake").imageScale(.small).foregroundStyle(.secondary)
                    } maximumValueLabel: {
                        Image(systemName: "cloud.snow.fill").imageScale(.small).foregroundStyle(.secondary)
                    }
                    .disabled(!model.settings.snow.enabled || model.isPaused)
                }
                VStack(alignment: .leading, spacing: 6) {
                    Text("Light colours").font(.caption).foregroundStyle(.secondary)
                    PaletteRow(selection: palette)
                }
                .disabled(model.isPaused)
            }
            .padding(.horizontal, 16)
            .padding(.vertical, 14)

            Divider()

            HStack(spacing: 4) {
                Toggle(isOn: $model.isPaused) {
                    Label(model.isPaused ? "Paused" : "Pause", systemImage: model.isPaused ? "play.fill" : "pause.fill")
                }
                .toggleStyle(.button)
                .buttonStyle(.borderless)
                .help("Hide everything without changing your settings")

                Spacer()

                Button {
                    dismiss()
                    SettingsPresenter.willOpen()
                    openSettings()
                    SettingsPresenter.bringToFront()
                } label: {
                    Image(systemName: "gearshape")
                }
                .buttonStyle(.borderless)
                .help("Settings")
                .accessibilityLabel("Settings")
                .keyboardShortcut(",")

                Button {
                    NSApp.terminate(nil)
                } label: {
                    Image(systemName: "power")
                }
                .buttonStyle(.borderless)
                .help("Quit Wintry")
                .accessibilityLabel("Quit Wintry")
                .keyboardShortcut("q")
            }
            .font(.callout)
            .padding(.horizontal, 14)
            .padding(.vertical, 10)
        }
        .frame(width: 320)
    }

    private var header: some View {
        HStack(spacing: 10) {
            Image(systemName: "snowflake")
                .font(.system(size: 15, weight: .semibold))
                .foregroundStyle(.white)
                .frame(width: 30, height: 30)
                .background(Color(red: 0.12, green: 0.22, blue: 0.45), in: .rect(cornerRadius: 8, style: .continuous))
            VStack(alignment: .leading, spacing: 1) {
                Text("Wintry").font(.headline)
                Text(status).font(.caption).foregroundStyle(.secondary)
            }
        }
    }

    private var status: String {
        if model.isPaused { return "Paused" }
        let s = model.settings
        var parts: [String] = []
        if s.snow.enabled { parts.append("Snowing") }
        let lights = [s.menuBarLights.enabled, s.dockLights.enabled].filter { $0 }.count
        if lights > 0 { parts.append(lights == 1 ? "1 light string" : "\(lights) light strings") }
        if s.pointer.enabled { parts.append(s.pointer.effect.title) }
        return parts.isEmpty ? "Everything is off" : parts.joined(separator: " · ")
    }

    private var dockAccess: Bool { model.dockAccessGranted }

    private var dockLights: Binding<Bool> {
        Binding {
            model.settings.dockLights.enabled
        } set: { on in
            model.settings.dockLights.enabled = on
            if on && !DockLocator.isTrusted {
                DockLocator.requestAccess()
                DockLocator.openAccessibilitySettings()
            }
        }
    }

    /// One palette for both strings from the menu; Settings can still set them apart.
    private var palette: Binding<LightPalette> {
        Binding {
            model.settings.menuBarLights.palette
        } set: { value in
            model.settings.menuBarLights.palette = value
            model.settings.dockLights.palette = value
        }
    }
}

private struct FeatureTile: View {
    let title: String
    let symbol: String
    @Binding var isOn: Bool
    var note: String?
    @State private var hovering = false

    var body: some View {
        Button {
            isOn.toggle()
        } label: {
            VStack(alignment: .leading, spacing: 8) {
                Image(systemName: symbol)
                    .font(.system(size: 15, weight: .medium))
                    .foregroundStyle(isOn ? Color.white : Color.secondary)
                    .frame(width: 28, height: 28)
                    .background(isOn ? Color.accentColor : Color.primary.opacity(0.08), in: .circle)
                VStack(alignment: .leading, spacing: 1) {
                    Text(title).font(.callout.weight(.medium)).lineLimit(1)
                    if let note {
                        Label(note, systemImage: "exclamationmark.triangle.fill")
                            .font(.caption)
                            .foregroundStyle(.orange)
                            .labelStyle(.titleAndIcon)
                    } else {
                        Text(isOn ? "On" : "Off").font(.caption).foregroundStyle(.secondary)
                    }
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(10)
            .background(Color.primary.opacity(hovering ? 0.09 : 0.05), in: .rect(cornerRadius: 11, style: .continuous))
            .contentShape(.rect(cornerRadius: 11, style: .continuous))
        }
        .buttonStyle(.plain)
        .onHover { hovering = $0 }
        .animation(.snappy(duration: 0.16), value: hovering)
        .animation(.snappy(duration: 0.2), value: isOn)
        .accessibilityLabel(title)
        .accessibilityValue(note ?? (isOn ? "On" : "Off"))
        .accessibilityAddTraits(.isToggle)
    }
}

import AppKit
import SwiftUI

@MainActor
enum WelcomePresenter {
    private static let completedKey = "welcome.completed"
    private static var window: NSWindow?
    private static var closeObserver: NSObjectProtocol?

    static func showIfFirstLaunch() {
        guard !UserDefaults.standard.bool(forKey: completedKey) else { return }
        show()
    }

    static func show() {
        if let window {
            window.makeKeyAndOrderFront(nil)
            NSApp.activate()
            return
        }
        let window = NSWindow(contentRect: CGRect(x: 0, y: 0, width: 500, height: 560),
                              styleMask: [.titled, .closable, .fullSizeContentView], backing: .buffered, defer: false)
        window.titlebarAppearsTransparent = true
        window.titleVisibility = .hidden
        window.isMovableByWindowBackground = true
        window.isReleasedWhenClosed = false
        window.contentView = NSHostingView(rootView: WelcomeView(model: AppModel.shared) { finish() })
        window.center()
        self.window = window

        NSApp.setActivationPolicy(.regular)
        window.makeKeyAndOrderFront(nil)
        NSApp.activate()
        closeObserver = NotificationCenter.default.addObserver(forName: NSWindow.willCloseNotification,
                                                               object: window, queue: .main) { _ in
            MainActor.assumeIsolated { cleanUp() }
        }
    }

    private static func finish() {
        window?.close()
    }

    private static func cleanUp() {
        UserDefaults.standard.set(true, forKey: completedKey)
        if let closeObserver { NotificationCenter.default.removeObserver(closeObserver) }
        closeObserver = nil
        window = nil
        if !NSApp.windows.contains(where: { $0.isVisible && $0.styleMask.contains(.titled) }) {
            NSApp.setActivationPolicy(.accessory)
        }
    }
}

private enum WelcomeStep: Int, CaseIterable {
    case hello, choose, done
}

private struct WelcomeView: View {
    @Bindable var model: AppModel
    let onFinish: () -> Void
    @State private var step = WelcomeStep.hello
    @State private var appeared = false
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    var body: some View {
        ZStack {
            background
            VStack(spacing: 0) {
                Group {
                    switch step {
                    case .hello: hello
                    case .choose: choose
                    case .done: done
                    }
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                .transition(reduceMotion ? .opacity : .asymmetric(
                    insertion: .opacity.combined(with: .offset(x: 24)),
                    removal: .opacity.combined(with: .offset(x: -24))))
                footer
            }
            .padding(28)
            .padding(.top, 12)
        }
        .frame(width: 500, height: 560)
        .environment(\.colorScheme, .dark)
        .onAppear { appeared = true }
    }

    private var background: some View {
        ZStack {
            LinearGradient(colors: [Color(red: 0.03, green: 0.05, blue: 0.13), Color(red: 0.1, green: 0.12, blue: 0.3)],
                           startPoint: .top, endPoint: .bottom)
            AboutSnow(paused: reduceMotion, tint: .white)
        }
        .ignoresSafeArea()
    }

    // MARK: Steps

    private var hello: some View {
        VStack(spacing: 14) {
            Spacer()
            Image(nsImage: NSApp.applicationIconImage)
                .resizable()
                .interpolation(.high)
                .frame(width: 128, height: 128)
                .shadow(color: .black.opacity(0.4), radius: 20, y: 10)
                .scaleEffect(appeared || reduceMotion ? 1 : 0.85)
                .opacity(appeared ? 1 : 0)
                .animation(.spring(response: 0.45, dampingFraction: 0.8), value: appeared)
            Text("Welcome to Wintry")
                .font(.system(size: 30, weight: .bold, design: .rounded))
                .staggered(1, appeared, reduceMotion)
            Text("Snow, string lights and a little sparkle for your Mac.\nIt's already snowing: move a window and watch.")
                .multilineTextAlignment(.center)
                .foregroundStyle(.secondary)
                .staggered(2, appeared, reduceMotion)
            Spacer()
        }
    }

    private var choose: some View {
        VStack(alignment: .leading, spacing: 16) {
            VStack(alignment: .leading, spacing: 4) {
                Text("Pick your decorations").font(.title2.weight(.bold))
                Text("Everything changes right away. You can fine-tune it later in Settings.")
                    .foregroundStyle(.secondary)
            }
            VStack(spacing: 8) {
                ChoiceRow(symbol: "snowflake", tint: .blue, title: "Snow",
                          detail: "Settles on windows and slides off when you drag them.",
                          isOn: $model.settings.snow.enabled)
                ChoiceRow(symbol: "lightbulb.2", tint: .orange, title: "Menu bar lights",
                          detail: "A string of bulbs under the menu bar.",
                          isOn: $model.settings.menuBarLights.enabled)
                ChoiceRow(symbol: "dock.rectangle", tint: .green, title: "Dock lights",
                          detail: model.dockAccessGranted
                              ? "Lights along the top of the Dock."
                              : "Needs Accessibility access to find the Dock.",
                          isOn: dockLights)
                ChoiceRow(symbol: "sparkles", tint: .purple, title: "Pointer effect",
                          detail: "Sparkles that follow the pointer while it moves.",
                          isOn: $model.settings.pointer.enabled)
            }
            Spacer(minLength: 0)
        }
    }

    private var done: some View {
        VStack(spacing: 16) {
            Spacer()
            Image(systemName: "menubar.arrow.up.rectangle")
                .font(.system(size: 44, weight: .light))
                .foregroundStyle(.white.opacity(0.9))
            Text("Wintry lives in the menu bar")
                .font(.title2.weight(.bold))
            Text("Click the snowflake for quick switches and fireworks.\nShake the pointer left and right to whip up a flurry.")
                .multilineTextAlignment(.center)
                .foregroundStyle(.secondary)
            ChoiceRow(symbol: "power", tint: .gray, title: "Open at login",
                      detail: "Wintry starts quietly with your Mac.", isOn: $model.launchAtLogin)
                .frame(width: 340)
                .padding(.top, 8)
            Spacer()
        }
    }

    // MARK: Footer

    private var footer: some View {
        HStack {
            HStack(spacing: 6) {
                ForEach(WelcomeStep.allCases, id: \.self) { s in
                    Capsule()
                        .fill(s == step ? Color.white : Color.white.opacity(0.25))
                        .frame(width: s == step ? 18 : 6, height: 6)
                }
            }
            .animation(.snappy(duration: 0.22), value: step)
            .accessibilityElement()
            .accessibilityLabel("Step \(step.rawValue + 1) of \(WelcomeStep.allCases.count)")
            Spacer()
            if step != .hello {
                Button("Back") { go(-1) }
                    .controlSize(.large)
                    .buttonStyle(.borderless)
            }
            Button(step == .done ? "Done" : "Continue") {
                step == .done ? onFinish() : go(1)
            }
            .controlSize(.large)
            .prominentGlassButton()
            .keyboardShortcut(.defaultAction)
        }
    }

    private func go(_ delta: Int) {
        guard let next = WelcomeStep(rawValue: step.rawValue + delta) else { return }
        withAnimation(reduceMotion ? nil : .smooth(duration: 0.28)) { step = next }
    }

    private var dockLights: Binding<Bool> {
        Binding {
            model.settings.dockLights.enabled
        } set: { on in
            model.settings.dockLights.enabled = on
            if on && !DockLocator.isTrusted {
                DockLocator.requestAccess()
            }
        }
    }
}

private struct ChoiceRow: View {
    let symbol: String
    let tint: Color
    let title: String
    let detail: String
    @Binding var isOn: Bool

    var body: some View {
        HStack(spacing: 12) {
            Image(systemName: symbol)
                .font(.system(size: 15, weight: .semibold))
                .foregroundStyle(.white)
                .frame(width: 32, height: 32)
                .background(tint.gradient, in: .rect(cornerRadius: 8, style: .continuous))
            VStack(alignment: .leading, spacing: 2) {
                Text(title).font(.body.weight(.medium))
                Text(detail).font(.caption).foregroundStyle(.secondary)
            }
            Spacer()
            Toggle(title, isOn: $isOn)
                .toggleStyle(.switch)
                .labelsHidden()
        }
        .padding(12)
        .cardBackground(radius: 14)
        .contentShape(.rect)
        .onTapGesture { isOn.toggle() }
    }
}

private extension View {
    func staggered(_ index: Int, _ appeared: Bool, _ reduceMotion: Bool) -> some View {
        self
            .opacity(appeared ? 1 : 0)
            .offset(y: appeared || reduceMotion ? 0 : 10)
            .animation(.spring(response: 0.45, dampingFraction: 0.8).delay(Double(index) * 0.08), value: appeared)
    }
}

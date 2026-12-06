import SwiftUI

extension LightPalette {
    var swiftUIColors: [Color] {
        colors.map { Color(red: Double($0.x), green: Double($0.y), blue: Double($0.z)) }
    }
}

/// Palette choice as colour chips instead of a text menu.
struct PaletteRow: View {
    @Binding var selection: LightPalette

    var body: some View {
        HStack(spacing: 8) {
            ForEach(LightPalette.allCases) { palette in
                Button {
                    selection = palette
                } label: {
                    HStack(spacing: -3) {
                        ForEach(Array(palette.swiftUIColors.prefix(4).enumerated()), id: \.offset) { _, color in
                            Circle()
                                .fill(color)
                                .frame(width: 11, height: 11)
                                .overlay(Circle().strokeBorder(.black.opacity(0.25), lineWidth: 0.5))
                        }
                    }
                    .padding(.horizontal, 7)
                    .frame(height: 24)
                    .background(Color.primary.opacity(selection == palette ? 0.12 : 0.04), in: .capsule)
                    .overlay(Capsule().strokeBorder(selection == palette ? Color.accentColor : .clear, lineWidth: 1.5))
                }
                .buttonStyle(.plain)
                .help(palette.title)
                .accessibilityLabel(palette.title)
                .accessibilityAddTraits(selection == palette ? .isSelected : [])
            }
        }
        .animation(.snappy(duration: 0.16), value: selection)
    }
}

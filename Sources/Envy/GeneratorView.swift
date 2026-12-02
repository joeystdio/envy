import AppKit
import EnvyCore
import SwiftUI

extension GeneratorOptions {
    private static let defaultsKey = "generatorOptions"

    /// The generator's options as last used, kept in the app's preferences.
    static var saved: GeneratorOptions {
        get {
            UserDefaults.standard.data(forKey: defaultsKey)
                .flatMap { try? JSONDecoder().decode(GeneratorOptions.self, from: $0) }?
                .normalized() ?? GeneratorOptions()
        }
        set { UserDefaults.standard.set(try? JSONEncoder().encode(newValue), forKey: defaultsKey) }
    }
}

/// A password manager's generator, in a popover next to a secret's value: a preview to copy or generate again,
/// and the options for a password, a passphrase or a key.
struct SecretGeneratorView: View {
    @Binding var options: GeneratorOptions
    let use: (String) -> Void
    @State private var value = ""
    @State private var copied = false

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Picker("Type", selection: $options.kind) {
                Text("Password").tag(GeneratorOptions.Kind.password)
                Text("Passphrase").tag(GeneratorOptions.Kind.passphrase)
                Text("Key").tag(GeneratorOptions.Kind.key)
            }
            .pickerStyle(.segmented)
            .labelsHidden()
            .frame(maxWidth: .infinity)

            VStack(alignment: .leading, spacing: 6) {
                HStack(alignment: .top, spacing: 6) {
                    GeneratedValueText(value: value)
                    Button(action: regenerate) { Image(systemName: "arrow.clockwise") }
                        .help("Generate another")
                    Button(action: copy) { Image(systemName: copied ? "checkmark" : "doc.on.doc") }
                        .help("Copy")
                }
                .buttonStyle(.borderless)
                .padding(10)
                .background(RoundedRectangle(cornerRadius: 6).fill(Color(nsColor: .textBackgroundColor)))
                .overlay(RoundedRectangle(cornerRadius: 6).stroke(Color(nsColor: .separatorColor)))
                Text(options.kind == .key ? "\(options.bits) bits of randomness" : "About \(options.bits) bits of randomness")
                    .font(.caption)
                    .foregroundStyle(.secondary)
            }

            Form {
                switch options.kind {
                case .password: passwordOptions
                case .passphrase: passphraseOptions
                case .key: keyOptions
                }
            }
            .formStyle(.columns)

            HStack {
                Spacer()
                Button("Use Value") { use(value) }
                    .keyboardShortcut(.defaultAction)
            }
        }
        .padding(16)
        .frame(width: 420)
        .onAppear(perform: regenerate)
        .onChange(of: options) { _, new in
            let normalized = new.normalized()
            guard normalized == new else {
                options = normalized
                return
            }
            GeneratorOptions.saved = new
            regenerate()
        }
    }

    @ViewBuilder private var passwordOptions: some View {
        LabeledContent("Length") {
            HStack {
                Slider(
                    value: Binding(get: { Double(options.length) }, set: { options.length = Int($0.rounded()) }),
                    in: Double(GeneratorOptions.lengthRange.lowerBound)...Double(GeneratorOptions.lengthRange.upperBound),
                    step: 1
                )
                Text("\(options.length)").monospacedDigit().frame(width: 28, alignment: .trailing)
            }
        }
        LabeledContent("Include") {
            HStack(spacing: 14) {
                Toggle("A-Z", isOn: $options.uppercase)
                Toggle("a-z", isOn: $options.lowercase)
                Toggle("0-9", isOn: $options.numbers)
                Toggle(GeneratorOptions.symbolSet, isOn: $options.symbols)
            }
            .toggleStyle(.checkbox)
        }
        LabeledContent("Minimum numbers") { NumberStepper(value: $options.minNumbers, range: GeneratorOptions.minimumRange) }
            .disabled(!options.numbers)
        LabeledContent("Minimum special") { NumberStepper(value: $options.minSymbols, range: GeneratorOptions.minimumRange) }
            .disabled(!options.symbols)
        Toggle("Avoid ambiguous characters (I, O, l, 0, 1)", isOn: $options.avoidAmbiguous)
    }

    @ViewBuilder private var passphraseOptions: some View {
        LabeledContent("Words") { NumberStepper(value: $options.words, range: GeneratorOptions.wordsRange) }
        LabeledContent("Separator") {
            // One character: typing replaces it rather than being cut off after the first.
            TextField("Separator", text: Binding(get: { options.separator }, set: { options.separator = String($0.suffix(GeneratorOptions.separatorLimit)) }), prompt: Text("None"))
                .labelsHidden()
                .font(.body.monospaced())
                .frame(width: 60)
        }
        Toggle("Capitalize", isOn: $options.capitalize)
        Toggle("Include a number", isOn: $options.includeNumber)
    }

    @ViewBuilder private var keyOptions: some View {
        Picker("Size", selection: $options.bytes) {
            ForEach(GeneratorOptions.byteSizes, id: \.self) { Text("\($0) bytes (\($0 * 8) bits)").tag($0) }
        }
        .fixedSize()
        Picker("Format", selection: $options.encoding) {
            Text("Hex").tag(GeneratorOptions.KeyEncoding.hex)
            Text("Base64").tag(GeneratorOptions.KeyEncoding.base64)
            Text("Base64 URL-safe").tag(GeneratorOptions.KeyEncoding.base64url)
        }
        .fixedSize()
    }

    private func regenerate() {
        value = SecretGenerator.generate(options)
        copied = false
    }

    private func copy() {
        let pasteboard = NSPasteboard.general
        pasteboard.clearContents()
        pasteboard.setString(value, forType: .string)
        // Clipboard managers that follow nspasteboard.org leave concealed items out of their history.
        pasteboard.setString("", forType: NSPasteboard.PasteboardType("org.nspasteboard.ConcealedType"))
        copied = true
    }

}

/// A number with a stepper next to it, lined up in the form's control column.
private struct NumberStepper: View {
    @Binding var value: Int
    let range: ClosedRange<Int>

    var body: some View {
        HStack(spacing: 6) {
            Text("\(value)").monospacedDigit().frame(minWidth: 16, alignment: .trailing)
            Stepper("", value: $value, in: range).labelsHidden()
        }
    }
}

/// The generated value in a monospaced font, digits in blue and symbols in red as password managers show them. A key or
/// password has no spaces to wrap at, and SwiftUI's Text would add a hyphen there that isn't part of the value.
private struct GeneratedValueText: NSViewRepresentable {
    let value: String

    func makeNSView(context: Context) -> NSTextField {
        let field = NSTextField(wrappingLabelWithString: "")
        field.isSelectable = true
        // Keeps the colours when the text is selected.
        field.allowsEditingTextAttributes = true
        field.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)
        return field
    }

    func updateNSView(_ field: NSTextField, context: Context) {
        let paragraph = NSMutableParagraphStyle()
        paragraph.lineBreakMode = .byWordWrapping
        paragraph.hyphenationFactor = 0
        let font = NSFont.monospacedSystemFont(ofSize: NSFont.systemFontSize, weight: .regular)
        let text = NSMutableAttributedString()
        for character in value {
            let color: NSColor = character.isASCII && character.isNumber ? .systemBlue : character.isLetter ? .labelColor : .systemRed
            text.append(NSAttributedString(string: String(character), attributes: [.font: font, .foregroundColor: color, .paragraphStyle: paragraph]))
        }
        field.attributedStringValue = text
    }

    func sizeThatFits(_ proposal: ProposedViewSize, nsView: NSTextField, context: Context) -> CGSize? {
        let width = proposal.width ?? 320
        let height = nsView.cell?.cellSize(forBounds: NSRect(x: 0, y: 0, width: width, height: .greatestFiniteMagnitude)).height ?? 20
        return CGSize(width: width, height: ceil(height))
    }
}

import DeclutrCore
import SwiftUI

/// A document on a card.
@MainActor @Observable final class Paper {
    let item: Item
    init(_ i: Item) { item = i }
    func load() {}
    func close() {}
}
struct PaperView: View { let paper: Paper; var body: some View { T(paper.item.name, 15, Look.soft) } }

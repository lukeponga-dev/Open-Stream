# Open Stream architecture

Open Stream follows **MVVM** (Model–View–ViewModel), Microsoft's standard
pattern for XAML/UWP apps, with a services layer for platform and network
work. Dependencies point one way:

```
View (XAML + code-behind)  ->  ViewModel  ->  Services  ->  Models
```

A layer may only reference layers to its right. Models reference nothing in
the app; ViewModels never reference Views or XAML controls; Services never
reference Views or ViewModels.

## Layers

| Layer | Folder | Contents | Rules |
| --- | --- | --- | --- |
| View | project root (`*Page.xaml`) | XAML layout, `x:Bind` bindings, focus/controller navigation, animations, navigation between pages | Code-behind handles only what needs the visual tree: focus, layout, container recycling, page navigation. No data loading, validation, or business rules. |
| ViewModel | `ViewModels/` | Observable state (`INotifyPropertyChanged` via `ViewModelBase`), commands (`ICommand`), section logic | No XAML control types. Dependencies arrive as constructor parameters (delegates or service interfaces) from the composition root. |
| Services | `Services/` | Stremio clients, settings/persistence, torrent/playback engines, diagnostics | No View/ViewModel references. Avoid `Windows.UI` types; return plain data. |
| Models | `Models/` | DTOs and domain data (`MetaItem`, `StreamItem`, …), JSON contexts | Plain data plus derived display strings only. |
| Commands | `Commands/` | `RelayCommand`, `AsyncRelayCommand` | Shared `ICommand` implementations. |
| Controls / Styles | `Controls/`, `Styles/` | Reusable controls, design tokens | Presentation only. |

## Composition root

`App` and `MainViewModel` wire concrete services into ViewModels (for
example, `MainViewModel` passes `PrototypeSettings.GetLibrary` to
`LibraryViewModel`). Views set command callbacks that need navigation
(for example, `LibraryViewModel.PlayDirectUrlCommand`), following the
existing `PlayerViewModel` pattern. Nothing else constructs services
ad hoc; new dependencies are added at the composition root.

## Binding conventions

- Prefer compiled `{x:Bind}` with explicit `Mode`.
- Collections the View displays are `ObservableCollection<T>` on the
  ViewModel, bound via `ItemsSource`; code-behind does not populate
  `Items` directly.
- User actions bind to commands where practical. Event handlers remain
  acceptable for visual-tree concerns (focus, size, container recycling,
  item-click navigation).

## Migration status

The app predates this structure; logic is moving out of code-behind one
section at a time, each step behaviour-preserving and separately
compile-checked in Visual Studio before merging.

- [x] `MainPage` split into section partial classes (PR #4)
- [x] Library / Playback Lab: items, refresh, direct-URL validation and
      command on `LibraryViewModel`
- [ ] Settings / playback server -> `SettingsViewModel`
- [ ] Account / profiles / add-on sync -> `AccountViewModel`
- [ ] Add-ons -> `AddonsViewModel`
- [ ] Discover / search -> `SearchViewModel`
- [ ] Home / featured / shelves -> `HomeViewModel`
- [ ] Details page -> `DetailsViewModel`
- [ ] Player page (already partly on `PlayerViewModel`)
- [ ] Service interfaces + single composition root in `App`
- [ ] Move pages into `Views/`

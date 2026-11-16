#!/usr/bin/env swift
// Opens the desktop app in a real window, optionally clicks once in it, captures the window, and closes Swarf: the
// macOS version of capture.ps1. For checking a change in the real app (the owner allows real windows for testing; close
// them afterwards).
//
// Synthetic input goes to Swarf's window only: before the click it checks that Swarf is the frontmost app, and stops if
// it isn't (a test once typed into another app). Window fractions are of the window as macOS lays it out (points), so
// a Retina display's scale doesn't matter; the screenshot is at the display's full resolution.
//
// macOS asks for two permissions, given to the app the script runs from (Terminal, iTerm or VS Code) in System
// Settings, Privacy & Security: Screen Recording to capture the window, and Accessibility to click. Without them macOS
// doesn't refuse: it captures only the desktop behind the window and drops the click. So the script checks both first
// and stops, rather than saving a picture of the wallpaper.
//
//   swift tools/desktop/capture.swift --exe src/Kerf.Swarf.Desktop/bin/Release/net10.0/Swarf \
//       --file my-sheet.swarf --out shot.png --click 0.66 0.42
import AppKit
import ApplicationServices
import CoreGraphics
import Foundation

// Swarf once started, so every way out closes it, failures included (exit skips defer).
var started: Process?

func fail(_ message: String) -> Never {
    if let started, started.isRunning { started.terminate() }
    FileHandle.standardError.write("capture: \(message)\n".data(using: .utf8)!)
    exit(1)
}

// ----- Arguments, as capture.ps1 takes them

var exe: String?, file: String?, out: String?
var click: (x: Double, y: Double)?
var waitSeconds = 5.0
var args = CommandLine.arguments.dropFirst()
func next(_ name: String) -> String {
    guard let value = args.popFirst() else { fail("\(name) needs a value.") }
    return value
}
while let arg = args.popFirst() {
    switch arg {
    case "--exe": exe = next(arg)        // Swarf, the app host beside Swarf.dll in a build or a published folder
    case "--file": file = next(arg)      // a .swarf sheet to open; none opens an empty one
    case "--out": out = next(arg)        // the screenshot (.png)
    case "--click":                      // optional click, as fractions of the window (0..1), for example 0.66 0.42
        guard let x = Double(next(arg)), let y = Double(next(arg)), (0...1).contains(x), (0...1).contains(y) else {
            fail("--click takes two fractions of the window, each from 0 to 1.")
        }
        click = (x, y)
    case "--wait":                       // how long Swarf has to start and evaluate before anything happens
        guard let s = Double(next(arg)), s >= 0 else { fail("--wait takes a number of seconds.") }
        waitSeconds = s
    default: fail("unknown argument \(arg). Takes --exe, --out, and optionally --file, --click x y and --wait s.")
    }
}
guard let exe, let out else { fail("--exe and --out are required.") }
let exeUrl = URL(fileURLWithPath: exe).standardizedFileURL
guard FileManager.default.isExecutableFile(atPath: exeUrl.path) else { fail("\(exe) isn't an executable file.") }

// ----- Permissions, checked before anything opens

guard CGPreflightScreenCaptureAccess() else {
    CGRequestScreenCaptureAccess()
    fail("this terminal can't record the screen. Allow it under Privacy & Security, Screen Recording, restart it, and run again.")
}
if click != nil && !AXIsProcessTrusted() {
    fail("this terminal can't click for you. Allow it under Privacy & Security, Accessibility, and run again.")
}

// ----- Start Swarf and find its window

let swarf = Process()
swarf.executableURL = exeUrl
swarf.currentDirectoryURL = exeUrl.deletingLastPathComponent()
if let file { swarf.arguments = [URL(fileURLWithPath: file).standardizedFileURL.path] }
do { try swarf.run() } catch { fail("couldn't start \(exe): \(error.localizedDescription)") }
started = swarf
let pid = swarf.processIdentifier

func pause(_ seconds: Double) { Thread.sleep(forTimeInterval: seconds) }

// Swarf's main window: the largest window of its process at the normal level that's on screen. Avalonia keeps other,
// hidden windows (the menu bar's, tooltips') in the same process.
func mainWindow() -> (id: CGWindowID, bounds: CGRect)? {
    let all = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []
    return all.compactMap { w -> (CGWindowID, CGRect)? in
        guard (w[kCGWindowOwnerPID as String] as? Int32) == pid, (w[kCGWindowLayer as String] as? Int) == 0,
              let id = w[kCGWindowNumber as String] as? CGWindowID,
              let b = w[kCGWindowBounds as String] as? NSDictionary, let rect = CGRect(dictionaryRepresentation: b) else { return nil }
        return (id, rect)
    }.max { $0.1.width * $0.1.height < $1.1.width * $1.1.height }
}

func run() {
    let deadline = Date().addingTimeInterval(30)
    var window = mainWindow()
    while window == nil && swarf.isRunning && Date() < deadline {
        pause(0.5)
        window = mainWindow()
    }
    guard swarf.isRunning else { fail("Swarf exited (code \(swarf.terminationStatus)) before its window appeared.") }
    guard var (id, bounds) = window else { fail("Swarf's window didn't appear within 30 s.") }
    pause(waitSeconds)
    guard swarf.isRunning else { fail("Swarf exited (code \(swarf.terminationStatus)) while it was starting.") }
    if let moved = mainWindow() { (id, bounds) = moved }

    if let click {
        let app = NSRunningApplication(processIdentifier: pid)
        app?.activate()
        pause(0.5)
        let frontmost = { NSWorkspace.shared.frontmostApplication?.processIdentifier == pid }
        guard frontmost() else { fail("Swarf isn't the frontmost app: stopped before clicking.") }
        // Global display coordinates, top left at the top left of the main display, as the window list gives them.
        let point = CGPoint(x: bounds.minX + bounds.width * click.x, y: bounds.minY + bounds.height * click.y)
        CGEvent(mouseEventSource: nil, mouseType: .mouseMoved, mouseCursorPosition: point, mouseButton: .left)?.post(tap: .cghidEventTap)
        pause(0.3)
        guard frontmost() else { fail("Swarf isn't the frontmost app: stopped before clicking.") }
        CGEvent(mouseEventSource: nil, mouseType: .leftMouseDown, mouseCursorPosition: point, mouseButton: .left)?.post(tap: .cghidEventTap)
        pause(0.06)
        CGEvent(mouseEventSource: nil, mouseType: .leftMouseUp, mouseCursorPosition: point, mouseButton: .left)?.post(tap: .cghidEventTap)
        pause(2)
    }

    // screencapture -l captures that window even if something covers it; -o leaves out its shadow, -x the shutter sound.
    let outUrl = URL(fileURLWithPath: out).standardizedFileURL
    try? FileManager.default.removeItem(at: outUrl)
    let capture = Process()
    capture.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture")
    capture.arguments = ["-x", "-o", "-l", String(id), outUrl.path]
    do { try capture.run() } catch { fail("couldn't run screencapture: \(error.localizedDescription)") }
    capture.waitUntilExit()
    guard capture.terminationStatus == 0, FileManager.default.fileExists(atPath: outUrl.path) else {
        fail("screencapture failed (code \(capture.terminationStatus)).")
    }
    print("Saved \(outUrl.path)")
}

run()
if swarf.isRunning { swarf.terminate() }

"""Exercise the Blazor app and real API in fresh processes and browser sessions."""
import csv
import os
from pathlib import Path

from playwright.sync_api import expect, sync_playwright

from harness import API, server

WEB = API.parents[4] / "TeamDesk.Web/bin/Release/net10.0/TeamDesk.Web.dll"
TITLE = "Dock station for the dispatch desk"


def button(page, name):
    return page.get_by_role("button", name=name, exact=True)


def capture(page, name):
    directory = os.environ.get("TEAMDESK_SCREENSHOTS")
    if directory:
        path = Path(directory)
        path.mkdir(parents=True, exist_ok=True)
        page.mouse.move(0, 0)
        page.screenshot(path=path / (name + ".png"), animations="disabled")


def exercise(browser, url):
    page = browser.new_page(viewport={"width": 1440, "height": 960})
    errors = []
    page.on("pageerror", lambda error: errors.append(str(error)))
    page.set_default_timeout(12000)
    page.goto(url)

    def login(name):
        page.locator(".profile").filter(has_text=name).click()
        page.locator(".requests tbody tr").first.wait_for()

    def logout():
        button(page, "Sign out").click()
        page.locator(".profile").first.wait_for()

    def inspect():
        button(page, TITLE).click()
        page.get_by_role("dialog").wait_for()

    def fit():
        assert page.evaluate("document.documentElement.scrollWidth <= innerWidth"), "Page overflows"

    page.locator(".profile").first.wait_for()
    capture(page, "workspace")
    login("Jordan Lee")
    fit()
    capture(page, "queue")
    button(page, "Next page").click()
    expect(page.locator(".pager")).to_contain_text("Page 2 of")
    button(page, "Insights").click()
    expect(page.locator(".plot .day")).to_have_count(14)
    capture(page, "insights")
    logout()

    login("Alex Morgan")
    button(page, "New request").click()
    dialog = page.get_by_role("dialog")
    dialog.get_by_label("Title").fill(TITLE)
    dialog.get_by_label("Description").fill("Connect both dispatch monitors and the wired scanner before next shift.")
    dialog.get_by_label("Category").select_option(label="Equipment")
    dialog.get_by_label("Priority").select_option(label="High")
    dialog.get_by_label("Estimated cost").fill("1275")
    dialog.get_by_label("Estimated cost").blur()
    expect(dialog).to_contain_text("A manager must approve this amount.")
    capture(page, "submission")
    button(dialog, "Submit request").click()
    expect(dialog).to_contain_text(TITLE)
    expect(button(dialog, "Claim request")).to_have_count(0)
    button(dialog, "Close").click()
    expect(dialog).not_to_be_visible()
    page.reload()
    expect(button(page, TITLE)).to_be_visible(timeout=12000)
    logout()

    login("Jordan Lee")
    inspect()
    button(dialog, "Claim request").click()
    expect(dialog).to_contain_text("started the review")
    expect(button(dialog, "Approve")).to_have_count(0)
    dialog.get_by_label("Note").fill("Vendor quote attached to the purchase order. Ready for manager review.")
    button(dialog, "Add comment").click()
    expect(dialog).to_contain_text("commented")
    button(dialog, "Close").click()
    expect(dialog).not_to_be_visible()
    logout()

    login("Priya Shah")
    inspect()
    button(dialog, "Take over").click()
    expect(button(dialog, "Approve")).to_be_enabled()
    capture(page, "review")
    button(dialog, "Approve").click()
    button(dialog, "Mark fulfilled").click()
    expect(dialog).to_contain_text("marked it fulfilled")
    expect(dialog.locator(".history li")).to_have_count(6)
    capture(page, "fulfilled")
    button(dialog, "Close").click()
    expect(dialog).not_to_be_visible()
    # A Blazor event makes the reset control visible after the circuit receives the text.
    search = page.get_by_label("Search by title or ID")
    search.fill(TITLE)
    expect(search).to_have_value(TITLE)
    expect(button(page, "Reset")).to_be_visible()
    button(page, "Search").click()
    expect(page.locator(".requests tbody tr")).to_have_count(1)
    with page.expect_download() as download:
        button(page, "Export CSV").click()
    with download.value.path().open(encoding="utf-8-sig", newline="") as file:
        rows = list(csv.DictReader(file))
        assert len(rows) == 1 and rows[0]["Title"] == TITLE and rows[0]["Status"] == "Fulfilled"
    logout()

    page.set_viewport_size({"width": 390, "height": 844})
    login("Alex Morgan")
    fit()
    capture(page, "phone")
    inspect()
    expect(dialog).to_contain_text("Fulfilled")
    fit()
    button(dialog, "Close").click()
    expect(dialog).not_to_be_visible()
    button(page, "Insights").click()
    expect(page.locator(".plot .day")).to_have_count(14)
    fit()
    assert not errors, errors
    print("Verified sign-in, queue, pagination, creation, session restore, manager handoff, history, CSV and mobile views.")


if __name__ == "__main__":
    with server(count=160) as port:
        def connect(env):
            env["TeamDeskApi__BaseAddress"] = f"http://127.0.0.1:{port}/"

        with server(api=WEB, setup=connect, probe="/") as web, sync_playwright() as playwright:
            browser = playwright.chromium.launch(executable_path=os.getenv("CHROMIUM_PATH"))
            try:
                exercise(browser, f"http://127.0.0.1:{web}/")
            finally:
                browser.close()

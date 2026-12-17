var
  Branded: Boolean;
  ClassicButton: TNewButton;
  NextText: String;

function Mount(Form, Next, Options: HWND; Logo, Studio, Locale, Version: String): Boolean;
  external 'Mount@files:Feelven.dll stdcall delayload setuponly';
procedure Screen(Page: Integer);
  external 'Screen@files:Feelven.dll stdcall delayload setuponly';
procedure Progress(Current, Total: Integer);
  external 'Progress@files:Feelven.dll stdcall delayload setuponly';
procedure Unmount;
  external 'Unmount@files:Feelven.dll stdcall delayload setuponly';

procedure Classic(Sender: TObject);
begin
  if not Branded then exit;
  Branded := False;
  Unmount;
  ClassicButton.Visible := False;
  WizardForm.NextButton.Caption := NextText;
  WizardForm.ActiveControl := WizardForm.DirEdit;
end;

procedure InitializeWizard;
begin
  if WizardSilent or (ExpandConstant('{param:CLASSIC|0}') = '1') then exit;
  ClassicButton := TNewButton.Create(WizardForm);
  ClassicButton.Parent := WizardForm;
  ClassicButton.OnClick := @Classic;
  ClassicButton.Caption := 'F2';
  ClassicButton.Visible := False;
  try
    ExtractTemporaryFile('icon-source.png');
    ExtractTemporaryFile('Studio.png');
    Branded := Mount(WizardForm.Handle, WizardForm.NextButton.Handle, ClassicButton.Handle,
      ExpandConstant('{tmp}\icon-source.png'), ExpandConstant('{tmp}\Studio.png'), ActiveLanguage, 'v{#Version}   /   {#Arch}');
  except
    Log(GetExceptionMessage);
    Branded := False;
  end;
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := Branded and ((PageID = wpSelectTasks) or (PageID = wpReady));
end;

procedure CurPageChanged(PageID: Integer);
begin
  if not Branded then exit;
  if PageID = wpSelectDir then begin
    NextText := WizardForm.NextButton.Caption;
    WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall);
    Screen(0);
  end else if PageID = wpInstalling then Screen(1)
  else if PageID = wpFinished then Screen(2)
  else Screen(-1);
end;

procedure CurInstallProgressChanged(CurProgress, MaxProgress: Integer);
begin
  if Branded then Progress(CurProgress, MaxProgress);
end;

procedure DeinitializeSetup;
begin
  if Branded then Unmount;
end;

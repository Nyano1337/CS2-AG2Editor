# Run after ./build.ps1 with pwsh -STA -File tests/AG2.Tests/NodeSearchSmoke.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
foreach ($name in 'AG2.Core','AG2.Editor') {
    [Reflection.Assembly]::LoadFrom((Join-Path $repo ".build/$name.dll")) | Out-Null
}
$flags = [Reflection.BindingFlags]'Instance,NonPublic'
$window = [AG2.Editor.MainWindow]::new($null)
$window.ShowInTaskbar = $false
$doc = [AG2.Core.Kv3]::Parse(@'
{ m_pRootGraph={m_ID="root" m_graphType="BlendTree" m_nodes=[
    {_class="MainNode" m_ID="first" m_name="Aim" m_position=[0,0]
        m_pSecondaryGraph={m_ID="secondary" m_graphType="TransitionConduit" m_nodes=[
            {_class="NestedNode" m_ID="second" m_name="Aim" m_position=[200,100]},
            {_class="CNmGraphDocAimNode" m_ID="third" m_name="" m_position=[0,0]}
        ]}}
]}}
'@)
$window.Show()
try {
    $type = $window.GetType()
    $type.GetField('document',$flags).SetValue($window,$doc)
    $type.GetMethod('Refresh',$flags).Invoke($window,@($null,$false))
    $before = $doc.ToString()
    $type.GetField('saved',$flags).SetValue($window,$before)
    $script:failure = $null
    $window.Dispatcher.BeginInvoke([Action]{
        $dialog = $window.OwnedWindows[0]
        try {
            $header,$filters,$footer,$list = $dialog.Content.Children
            $scope,$query = $header.Children
            $alias,$byId,$byType,$label,$kind = $filters.Children
            if ($dialog.Title -ne '查找节点' -or $kind.SelectedItem -ne '全部' -or $footer.Children[1].Text) { throw 'Unexpected initial search state' }
            $query.Text = 'aI'
            if ($list.Items.Count -ne 1) { throw 'Current scope must only match the root alias' }
            $scope.Children[1].IsChecked = $true
            if ($list.Items.Count -ne 2 -or $list.Items[1].Graph.Path -notlike '*[[]secondary]*') { throw 'Missing secondary graph result or matched class name' }
            $query.Text = 'aIm'
            $byType.IsChecked = $true
            if ($list.Items.Count -ne 1 -or $list.Items[0].Node.S('m_ID') -ne 'third') { throw 'Type search missed unnamed node' }
            $query.Text = 'CNmGraphDocAimNode'
            $kind.SelectedItem = 'BlendTree'
            if ($list.Items.Count) { throw 'Graph type filter ignored' }
            $kind.SelectedItem = 'TransitionConduit'
            if ($list.Items.Count -ne 1) { throw 'Full class and graph type did not match' }
            $scope.Children[0].IsChecked = $true
            if ($list.Items.Count) { throw 'Graph type overrode current scope' }
            $scope.Children[1].IsChecked = $true
            $query.Text = ''
            if ($list.Items.Count -ne 2) { throw 'Filtering by graph type alone missed nodes' }
            $alias.IsChecked = $true
            $query.Text = 'aim'
            $kind.SelectedItem = '全部'
            $byId.IsChecked = $true
            if ($list.Items.Count) { throw 'ID search matched an alias' }
            $query.Text = 'ECON'
            if ($list.Items.Count -ne 1 -or $list.SelectedItem.Id -ne 'second') { throw 'Partial ID did not find secondary node' }
            $scope.Children[0].IsChecked = $true
            if ($list.Items.Count) { throw 'Current ID search included a child graph' }
            $scope.Children[1].IsChecked = $true
            $query.Text = 'SECOND'
            $kind.SelectedItem = 'BlendTree'
            if ($list.Items.Count) { throw 'ID search ignored graph type' }
            $kind.SelectedItem = 'TransitionConduit'
            if ($list.Items.Count -ne 1) { throw 'Failed to find full ID' }
            $footer.Children[0].RaiseEvent([System.Windows.RoutedEventArgs]::new([System.Windows.Controls.Button]::ClickEvent))
        } catch { $script:failure = $_; $dialog.Close() }
    }, [System.Windows.Threading.DispatcherPriority]::ApplicationIdle) | Out-Null
    $type.GetMethod('FindNode',$flags).Invoke($window,@())
    if ($script:failure) { throw $script:failure }
    $canvas = $type.GetField('canvas',$flags).GetValue($window)
    if ($canvas.GraphData.S('m_ID') -ne 'secondary' -or $canvas.Selected.S('m_ID') -ne 'second') { throw 'Did not navigate to selected alias' }
    if ($doc.ToString() -ne $before) { throw 'Searching changed the document' }
    'PASS node alias search: current/global, duplicate aliases, secondary graph navigation, unchanged document'
} finally {
    $window.GetType().GetField('saved',$flags).SetValue($window,$doc.ToString())
    $window.Close()
}

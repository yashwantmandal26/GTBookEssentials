using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace GTBook {
    public sealed class AppGuideView : UserControl {
        const int PageSize=4;
        readonly Label searchTitle=new Label(),summary=new Label(),pageLabel=new Label(),empty=new Label();
        readonly TextBox search=new TextBox();
        readonly WheelSafeComboBox categoryChoice=new WheelSafeComboBox();
        readonly RaisedButton clear=new RaisedButton(),previous=new RaisedButton(),next=new RaisedButton();
        readonly List<RaisedButton> categories=new List<RaisedButton>();
        readonly List<TopicCard> cards=new List<TopicCard>();
        readonly Font bodyFont=new Font("Segoe UI",9.5f),smallFont=new Font("Segoe UI",9f),boldFont=new Font("Segoe UI",10.5f,FontStyle.Bold),actionFont=new Font("Segoe UI",9f,FontStyle.Bold);
        List<GuideTopic> matches=new List<GuideTopic>();
        string category=AppGuide.Categories[0];int currentPage;bool layingOut,ready,syncingCategory;bool? compactLayout;
        public Action ContentHeightChanged,NavigationChanged;
        internal string SelectedCategory { get { return category; } }
        internal int ResultCount { get { return matches.Count; } }
        internal int PageCount { get { return Math.Max(1,(matches.Count+PageSize-1)/PageSize); } }
        internal string[] VisibleTopicIds { get { return cards.Select(card=>card.Topic.Id).ToArray(); } }
        internal TextBox SearchBox { get { return search; } }
        internal RaisedButton NextButton { get { return next; } }
        internal RaisedButton PreviousButton { get { return previous; } }
        internal ComboBox CategoryChoice { get { return categoryChoice; } }
        int S(float value){return (int)Math.Round(value*(IsHandleCreated?DeviceDpi/96f:1f));}
        public AppGuideView(){
            AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;BackColor=Theme.White;Font=bodyFont;TabStop=false;
            searchTitle.Text="Search shortcuts, modes or buttons";searchTitle.Font=actionFont;
            search.AccessibleName="Search the app guide";search.AccessibleDescription="Search all guide topics. Clear to return to the selected category.";
            search.Font=bodyFont;search.BorderStyle=BorderStyle.FixedSingle;search.BackColor=Theme.Ivory;search.ForeColor=Theme.Ink;
            clear.Text="Clear";clear.AccessibleName="Clear guide search";clear.Click+=(s,e)=>{search.Clear();search.Focus();};
            Controls.Add(search);Controls.Add(clear);Controls.Add(searchTitle);
            foreach(string name in AppGuide.Categories){
                var button=new RaisedButton{Text=name,Font=smallFont,AccessibleName=name+" guide topics",UseMnemonic=false};
                button.Click+=(s,e)=>SelectCategory(name);categories.Add(button);Controls.Add(button);
            }
            categoryChoice.DropDownStyle=ComboBoxStyle.DropDownList;categoryChoice.Font=bodyFont;categoryChoice.BackColor=Theme.Ivory;categoryChoice.ForeColor=Theme.Ink;
            categoryChoice.AccessibleName="Guide category";categoryChoice.Items.Add("All topics");categoryChoice.Items.AddRange(AppGuide.Categories);
            categoryChoice.SelectedIndexChanged+=(s,e)=>{if(!syncingCategory&&categoryChoice.SelectedItem!=null)SelectCategory(categoryChoice.SelectedItem.ToString());};
            Controls.Add(categoryChoice);
            summary.Font=actionFont;summary.ForeColor=Theme.OrangeInk;
            empty.Text="No matching topics. Try a shorter search, such as F3, Turbo, GPU or rear.";empty.Font=bodyFont;
            previous.Text="Previous";previous.AccessibleName="Previous guide page";previous.Font=smallFont;
            next.Text="Next";next.AccessibleName="Next guide page";next.Font=smallFont;
            pageLabel.Font=smallFont;pageLabel.TextAlign=ContentAlignment.MiddleCenter;
            previous.Click+=(s,e)=>MovePage(-1);next.Click+=(s,e)=>MovePage(1);
            Controls.Add(summary);Controls.Add(empty);Controls.Add(previous);Controls.Add(next);Controls.Add(pageLabel);
            foreach(var label in new[]{searchTitle,summary,pageLabel,empty}){label.UseMnemonic=false;label.AutoSize=false;label.BackColor=Theme.White;label.ForeColor=label==summary?Theme.OrangeInk:label==empty?Theme.Muted:Theme.Ink;}
            clear.Font=smallFont;clear.UseMnemonic=previous.UseMnemonic=next.UseMnemonic=false;
            search.TextChanged+=(s,e)=>{currentPage=0;RefreshTopics();if(NavigationChanged!=null)NavigationChanged();};
            ready=true;RefreshTopics();
        }
        internal void SelectCategory(string name){
            if(name!="All topics"&&!AppGuide.Categories.Contains(name))return;
            category=name;currentPage=0;
            if(search.Text.Length>0)search.Clear();else RefreshTopics();
            if(NavigationChanged!=null)NavigationChanged();
        }
        void MovePage(int delta){
            int target=Math.Max(0,Math.Min(PageCount-1,currentPage+delta));if(target==currentPage)return;
            currentPage=target;RefreshTopics();if(NavigationChanged!=null)NavigationChanged();
        }
        void RefreshTopics(){
            if(!ready||IsDisposed)return;
            matches=AppGuide.Find(category,search.Text);currentPage=Math.Min(currentPage,PageCount-1);
            foreach(var card in cards){Controls.Remove(card);card.Dispose();}cards.Clear();
            foreach(var topic in matches.Skip(currentPage*PageSize).Take(PageSize)){
                var card=new TopicCard(topic,boldFont,actionFont,bodyFont,smallFont);cards.Add(card);Controls.Add(card);
            }
            bool searching=!string.IsNullOrWhiteSpace(search.Text);
            foreach(var button in categories)button.Selected=!searching&&button.Text==category;
            syncingCategory=true;try{categoryChoice.SelectedItem=searching?"All topics":category;}finally{syncingCategory=false;}
            clear.Enabled=search.Text.Length>0;
            summary.Text=(searching?"Search results":category)+" · "+matches.Count+" "+(matches.Count==1?"topic":"topics");
            empty.Visible=matches.Count==0;previous.Enabled=currentPage>0;next.Enabled=currentPage+1<PageCount;
            pageLabel.Text="Page "+(currentPage+1)+" of "+PageCount;
            ReflowContent();
        }
        protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);if(ready)ReflowContent();}
        public void ReflowContent(){
            if(!ready||layingOut||IsDisposed)return;layingOut=true;
            try{
                int width=Math.Max(S(160),ClientSize.Width),gap=S(8),y=0;
                searchTitle.SetBounds(0,y,width,S(22));y=searchTitle.Bottom+S(5);
                clear.SetBounds(Math.Max(0,width-S(76)),y,S(76),S(34));
                search.SetBounds(0,y+S(3),Math.Max(S(60),clear.Left-gap),S(29));y=clear.Bottom+S(12);
                int x=0,rowHeight=S(34);bool compact=width<S(500);
                if(compactLayout!=compact){compactLayout=compact;foreach(var button in categories)button.Visible=!compact;categoryChoice.Visible=compact;}
                if(compact)categoryChoice.SetBounds(0,y,width,rowHeight);
                else foreach(var button in categories){
                        int bw=Math.Min(width,Math.Max(S(92),TextRenderer.MeasureText(button.Text,button.Font).Width+S(30)));
                        if(x>0&&x+bw>width){x=0;y+=rowHeight+gap;}
                        button.SetBounds(x,y,bw,rowHeight);x+=bw+gap;
                    }
                y+=rowHeight+S(13);summary.SetBounds(0,y,width,S(24));y=summary.Bottom+S(8);
                if(cards.Count==0){empty.SetBounds(0,y,width,Measure(empty,width));y=empty.Bottom+S(8);}
                int columns=width>=S(650)?2:1,cardGap=S(12),cardWidth=(width-cardGap*(columns-1))/columns;
                for(int i=0;i<cards.Count;i+=columns){
                    int row=0;
                    for(int col=0;col<columns&&i+col<cards.Count;col++){
                        var card=cards[i+col];int cardHeight=card.Reflow(cardWidth);card.Location=new Point(col*(cardWidth+cardGap),y);row=Math.Max(row,cardHeight);
                    }
                    for(int col=0;col<columns&&i+col<cards.Count;col++)cards[i+col].Height=row;
                    y+=row+cardGap;
                }
                int navHeight=S(34),navWidth=Math.Min(S(105),width/3);
                previous.SetBounds(0,y,navWidth,navHeight);next.SetBounds(width-navWidth,y,navWidth,navHeight);
                pageLabel.SetBounds(previous.Right+S(4),y,Math.Max(1,next.Left-previous.Right-S(8)),navHeight);
                int height=y+navHeight+S(4);
                if(Height!=height){Height=height;if(ContentHeightChanged!=null)ContentHeightChanged();}
            }finally{layingOut=false;}
        }
        static int Measure(Label label,int width){return TextRenderer.MeasureText(label.Text,label.Font,new Size(Math.Max(1,width),int.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.TextBoxControl|TextFormatFlags.NoPrefix).Height+6;}
        sealed class TopicCard : BufferedPanel {
            public readonly GuideTopic Topic;
            readonly Label title,how,effect,note;
            int S(float value){return (int)Math.Round(value*(IsHandleCreated?DeviceDpi/96f:1f));}
            public TopicCard(GuideTopic topic,Font titleFont,Font actionFont,Font bodyFont,Font noteFont){
                Topic=topic;BackColor=Theme.Pearl;AccessibleName=topic.Title;AccessibleRole=AccessibleRole.Grouping;
                title=Make(topic.Title,titleFont,Theme.Ink);how=Make(topic.How,actionFont,Theme.OrangeInk);
                effect=Make(topic.Effect,bodyFont,Theme.Ink);note=Make(topic.Note,noteFont,Theme.Muted);
                Controls.AddRange(new Control[]{title,how,effect,note});TabStop=false;
            }
            static Label Make(string text,Font font,Color colour){return new Label{Text=text,Font=font,ForeColor=colour,BackColor=Theme.Pearl,UseMnemonic=false,AutoSize=false,Visible=text.Length>0};}
            public int Reflow(int width){
                Width=width;int pad=S(15),inner=Math.Max(1,width-2*pad),y=S(13);
                foreach(var label in new[]{title,how,effect,note}){
                    if(label.Text.Length==0)continue;
                    label.SetBounds(pad,y,inner,Measure(label,inner));y=label.Bottom+S(label==title?4:7);
                }
                return y+S(6);
            }
        }
        protected override void Dispose(bool disposing){
            if(disposing){bodyFont.Dispose();smallFont.Dispose();boldFont.Dispose();actionFont.Dispose();}
            base.Dispose(disposing);
        }
    }
}
